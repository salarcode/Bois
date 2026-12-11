using Salar.BinaryBuffers;
using Salar.Bois.Serializers;
using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
// ReSharper disable AssignNullToNotNullAttribute
// ReSharper disable InconsistentNaming

namespace Salar.Bois.Types
{
	sealed class BoisTypeCompiler
	{
		internal struct ComputeResult
		{
			public Delegate Delegate;

			public MethodInfo Method;
		}

		internal static string GetTypeMethodName(Type type, bool serialize)
		{
#if NET
			var rnd = Random.Shared.Next();
#else
			var rnd = new Random().Next();
#endif
			var nameExtension = serialize ? "Writer" : "Reader";

			return $"Computed_{type.Name}_{nameExtension}_{rnd}";
		}

		internal static string GetTypeMethodName(string name)
		{
#if NET
			var rnd = Random.Shared.Next();
#else
			var rnd = new Random().Next();
#endif
			return $"Computed_{name}_{rnd}";
		}

#if EmitAssemblyOut && !NETCOREAPP
		private static TypeBuilder _outWriterModule = null;
		private static TypeBuilder _outWriterProgrammClass = null;
		private static AssemblyBuilder _outWriterAssemblyBuilder = null;
		private static string _writerAssemblyName;

		internal static ComputeResult ComputeWriterSaveAss(Type type, BoisComplexTypeInfo typeInfo, bool outputAssembly = true, Action<MethodInfo> beforeMehodBody = null)
		{
			var saveAssembly = _outWriterModule == null;

			if (_outWriterModule == null)
			{
				_writerAssemblyName = GetTypeMethodName(type, true) + ".exe";

				var daCtor = typeof(System.Diagnostics.DebuggableAttribute).GetConstructor(new Type[] { typeof(System.Diagnostics.DebuggableAttribute.DebuggingModes) });
				var daBuilder = new CustomAttributeBuilder(daCtor, new object[] {
					System.Diagnostics.DebuggableAttribute.DebuggingModes.DisableOptimizations |
					System.Diagnostics.DebuggableAttribute.DebuggingModes.Default });

				_outWriterAssemblyBuilder = AppDomain.CurrentDomain.DefineDynamicAssembly(
					name: new AssemblyName(_writerAssemblyName),
					access: AssemblyBuilderAccess.RunAndSave);

				_outWriterAssemblyBuilder.SetCustomAttribute(daBuilder);

				var moduleBuilder = _outWriterAssemblyBuilder.DefineDynamicModule(_writerAssemblyName);
				_outWriterProgrammClass = moduleBuilder.DefineType("Program", TypeAttributes.Public);

				_outWriterModule = _outWriterProgrammClass;

				var mainMethod = _outWriterProgrammClass.DefineMethod(name: "Main",
					attributes: MethodAttributes.Public | MethodAttributes.Static,
					returnType: null,
					parameterTypes: new Type[] { typeof(string[]) });

				var mailIl = mainMethod.GetILGenerator();
				mainMethod.InitLocals = true;
				mailIl.DeclareLocal(typeof(string));

				mailIl.Emit(OpCodes.Ldstr, "Hello World!");
				mailIl.Emit(OpCodes.Stloc_0);
				mailIl.Emit(OpCodes.Ldloc_0);
				mailIl.Emit(OpCodes.Call, (typeof(Console)).GetMethod("WriteLine", new Type[] { typeof(string) }));
				mailIl.Emit(OpCodes.Call, (typeof(Console)).GetMethod("ReadKey", new Type[0]));
				mailIl.Emit(OpCodes.Pop);
				mailIl.Emit(OpCodes.Ret);
			}
			else
			{
				_outWriterProgrammClass = _outWriterModule;
			}

			var ilMethod = _outWriterProgrammClass.DefineMethod(
				name: GetTypeMethodName(type, serialize: true),
				attributes: MethodAttributes.Public | MethodAttributes.Static,
				returnType: null,
				// Arg0: BufferWriterBase, Arg1: instance, Arg2: Encoding
				parameterTypes: new[] { typeof(BufferWriterBase).MakeByRefType(), type/*typeof(object)*/, typeof(Encoding) });

			ilMethod.DefineParameter(1, ParameterAttributes.None, "writer");
			ilMethod.DefineParameter(2, ParameterAttributes.None, "instance");
			ilMethod.DefineParameter(3, ParameterAttributes.None, "encoding");

			// this call is usefull for Recursive Methods
			beforeMehodBody?.Invoke(ilMethod);

			var il = ilMethod.GetILGenerator();

			ComputeWriter(il, type, typeInfo);

			// never forget
			il.Emit(OpCodes.Ret);


			if (saveAssembly && outputAssembly)
			{
				var generatedType = SaveAssemblyOutput_Writer();

				var delegateType = typeof(SerializeDelegate<,>).MakeGenericType(type, typeof(BufferWriterBase));
				var writerDelegate = generatedType.GetMethod(ilMethod.Name).CreateDelegate(delegateType);

				return new ComputeResult()
				{
					Method = ilMethod,
					Delegate = writerDelegate
				};
			}


			return new ComputeResult()
			{
				Method = ilMethod,
				Delegate = null
			};
		}

		internal static Type SaveAssemblyOutput_Writer()
		{
			var generatedType = _outWriterProgrammClass.CreateType();

			_outWriterAssemblyBuilder.SetEntryPoint(((Type)_outWriterProgrammClass).GetMethod("Main"));
			_outWriterAssemblyBuilder.Save(_writerAssemblyName);
			return generatedType;
		}

#endif

		public static ComputeResult ComputeWriter(Type type, BoisComplexTypeInfo typeInfo, Action<DynamicMethod> beforeMehodBody = null, Module containerModule = null, Type writerType = null)
		{
			writerType ??= typeof(BufferWriterBase);
			var module = containerModule ?? typeof(BoisSerializer).Module;

			var ilMethod = new DynamicMethod(
				name: GetTypeMethodName(type, serialize: true),
				returnType: null,
				// Arg0: ref TWriter, Arg1: instance, Arg2: Encoding
				parameterTypes: new[] { writerType.MakeByRefType(), type/*typeof(object)*/, typeof(Encoding) },
				m: module,
				skipVisibility: true);
#if NetFX || NETFRAMEWORK || NETSTANDARD || NET5_0_OR_GREATER || NETCOREAPP2_2_OR_GREATER
			ilMethod.DefineParameter(1, ParameterAttributes.None, "writer");
			ilMethod.DefineParameter(2, ParameterAttributes.None, "instance");
			ilMethod.DefineParameter(3, ParameterAttributes.None, "encoding");
#endif

			// this call is usefull for Recursive Methods
			beforeMehodBody?.Invoke(ilMethod);

			// the il generator
			var il = ilMethod.GetILGenerator();

			var previousWriterType = EmitGenerator.SetCurrentWriterType(writerType);
			try
			{
				ComputeWriter(il, type, typeInfo);
			}
			finally
			{
				EmitGenerator.SetCurrentWriterType(previousWriterType);
			}

			// never forget
			il.Emit(OpCodes.Ret);

			var delegateType = typeof(SerializeDelegate<,>).MakeGenericType(type, writerType);

			// the serializer method is ready
			var writerDelegate = ilMethod.CreateDelegate(delegateType);

			return new ComputeResult()
			{
				Delegate = writerDelegate,
				Method = ilMethod
			};
		}



		internal static void ComputeWriter(ILGenerator il, Type type, BoisComplexTypeInfo typeInfo)
		{
			switch (typeInfo.ComplexKnownType)
			{
				case EnComplexKnownType.Collection:
					EmitGenerator.WriteRootList(type, typeInfo, il);
					break;

				case EnComplexKnownType.Dictionary:
					EmitGenerator.WriteRootDictionary(type, typeInfo, il);
					break;

				case EnComplexKnownType.NameValueColl:
					EmitGenerator.WriteRootNameValueCol(type, typeInfo, il);
					return;

				case EnComplexKnownType.UnknownArray:
					EmitGenerator.WriteRootUnknownArray(type, typeInfo, il);
					break;

				case EnComplexKnownType.ISet:
					EmitGenerator.WriteRootISet(type, typeInfo, il);
					break;

				case EnComplexKnownType.Unknown:
				default:
					WriteRootObject(il, type, typeInfo);
					break;
			}
		}

		private static void WriteRootObject(ILGenerator il, Type type, BoisComplexTypeInfo typeInfo)
		{
			if (typeInfo.VersionedLevel != null)
			{
				// chosen here, while generating code, so normal types get exactly the code they always got
				WriteVersionedObject(il, type, typeInfo);
				return;
			}

			if (typeInfo.Members == null || typeInfo.Members.Length == 0)
			{
				// no member
				return;
			}

			//TODO: check the impact of removing object count
			WriteRootObjectMembersCount(il, type, typeInfo);

			foreach (var member in typeInfo.Members)
			{
				WriteRootObjectMember(member, type, il);
			}
		}

		/// <summary>
		/// A versioned type ([BoisContract(Versioned = true)]): its byte size, then slots 1..N in slot order.
		/// N is the highest slot that is a member, so reserved slots at the end are not written.
		/// A versioned base class is written first, as its own block with its own size and slots, inside this one.
		/// </summary>
		private static void WriteVersionedObject(ILGenerator il, Type type, BoisComplexTypeInfo typeInfo)
		{
			if (!type.IsValueType)
			{
				// CODE-FOR: if (instance == null) { PrimitiveWriter.WriteNullValue(ref writer); return; }
				var notNull = il.DefineLabel();
				il.LoadArgAuto(1, type); // instance
				il.Emit(OpCodes.Brtrue, notNull);

				il.Emit(OpCodes.Ldarg_0); // writer
				il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(PrimitiveWriter),
					nameof(PrimitiveWriter.WriteNullValue), typeof(BufferWriterBase)));
				il.Emit(OpCodes.Ret);

				il.MarkLabel(notNull);
			}

			WriteVersionedLevel(il, type, typeInfo.VersionedLevel);
		}

		/// <summary>
		/// One versioned class of the hierarchy: its block with the size prefix, its base class's block, then its own slots.
		/// </summary>
		private static void WriteVersionedLevel(ILGenerator il, Type type, VersionedLevel level)
		{
			// CODE-FOR: var start = VersionedWriter.Begin(ref writer);
			var start = il.DeclareLocal(typeof(int));
			EmitVersionedWriterCall(il, nameof(VersionedWriter.Begin), null);
			il.StoreLocal(start);

			if (level.Base != null)
				WriteVersionedLevel(il, type, level.Base);

			var slots = level.Slots;
			for (var i = 0; i < level.WrittenSlotCount; i++)
			{
				var slot = slots[i];
				if (slot.Member != null)
					WriteRootObjectMember((MemberInfo)slot.Member.Source, type, il);
				else
					WriteReservedSlot(il, type, ((BoisReservedAttribute)slot.Reservation.Source).Type);
			}

			// CODE-FOR: VersionedWriter.End(ref writer, start);
			EmitVersionedWriterCall(il, nameof(VersionedWriter.End), start);
		}

		/// <summary>
		/// Calls <see cref="VersionedWriter"/> Begin or End. Writer classes with their own overload get a direct call,
		/// so they skip the generic code shared by all classes and its type checks.
		/// </summary>
		private static void EmitVersionedWriterCall(ILGenerator il, string name, LocalBuilder start)
		{
			var writerType = EmitGenerator.ResolveBufferType(typeof(BufferWriterBase));
			var parameters = start == null ? new[] { writerType } : new[] { writerType, typeof(int) };
			var direct = typeof(VersionedWriter).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic, null, parameters, null);

			il.Emit(OpCodes.Ldarg_0); // writer
			if (direct != null)
				il.Emit(OpCodes.Ldind_Ref);
			if (start != null)
				il.LoadLocalValue(start);

			var genericParameters = start == null ? new[] { typeof(BufferWriterBase) } : new[] { typeof(BufferWriterBase), typeof(int) };
			il.Emit(OpCodes.Call, direct ?? EmitGenerator.GetGenericWriterMethod(typeof(VersionedWriter), name, genericParameters));
		}

		/// <summary>
		/// A reserved slot holds the cheapest value of the removed member's type: null for types that can be null,
		/// default(T) through the normal writer for the others.
		/// </summary>
		private static void WriteReservedSlot(ILGenerator il, Type containerType, Type reservedType)
		{
			var basicInfo = BoisTypeCache.GetBasicType(reservedType);
			if (basicInfo.KnownType != EnBasicKnownType.Unknown)
			{
				// written by the same code as a member of that type, so the bytes are exactly that type's
				WriteRootObjectBasicMember(reservedType, basicInfo, null, null, containerType, il, () =>
				{
					EmitDefaultValue(il, reservedType);
					return reservedType;
				});
				return;
			}

			if (!reservedType.IsValueType || Nullable.GetUnderlyingType(reservedType) != null)
			{
				// classes, collections, nullable structs and BoisSkip.Contract are all written as 0x40 when null
				il.Emit(OpCodes.Ldarg_0); // writer
				il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(PrimitiveWriter),
					nameof(PrimitiveWriter.WriteNullValue), typeof(BufferWriterBase)));
				return;
			}

			var complexInfo = BoisTypeCache.GetComplexTypeUnCached(reservedType);
			if (complexInfo.ComplexKnownType != EnComplexKnownType.Unknown)
				throw new InvalidTypeException(
					$"Reserved slot type '{BoisContractInfo.TypeName(reservedType)}' is a struct collection, which is not supported in a reserved slot.");

			// a struct: default(T) through its own writer
			var writerInfo = BoisTypeCache.GetRootTypeComputed(reservedType, false, true,
				EmitGenerator.ResolveBufferType(typeof(BufferWriterBase)));
			il.Emit(OpCodes.Ldarg_0); // writer
			EmitDefaultValue(il, reservedType);
			il.Emit(OpCodes.Ldarg_2); // Encoding
			il.Emit(OpCodes.Call, writerInfo.WriterMethod);
		}

		private static void EmitDefaultValue(ILGenerator il, Type type)
		{
			if (!type.IsValueType)
			{
				il.Emit(OpCodes.Ldnull);
				return;
			}

			var value = il.DeclareLocal(type);
			il.LoadLocalAddress(value);
			il.Emit(OpCodes.Initobj, type);
			il.LoadLocalValue(value);
		}

		private static void WriteRootObjectMembersCount(ILGenerator il, Type type, BoisComplexTypeInfo typeInfo)
		{
			if (type.IsExplicitStruct())
				// no null indicator and member count for structs
				return;

			var labelWriteCount = il.DefineLabel();
			var labelEndOfCode = il.DefineLabel();

			if (!type.IsValueType)
			{
				il.LoadArgAuto(1, type); // instance
				il.Emit(OpCodes.Brtrue_S, labelWriteCount);

				// CODE-FOR: PrimitiveWriter.WriteNullValue(writer);
				il.Emit(OpCodes.Ldarg_0); // BufferWriterBase
				il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(PrimitiveWriter),
					nameof(PrimitiveWriter.WriteNullValue), typeof(BufferWriterBase)));
				il.Emit(OpCodes.Nop);

				// CODE-FOR: return;
				il.Emit(OpCodes.Ret);

				// CODE-FOR: else
				il.Emit(OpCodes.Br_S, labelEndOfCode);
			}

			// CODE-FOR: writing member count
			il.MarkLabel(labelWriteCount);

			var memberCount = typeInfo.Members.Length;

			il.Emit(OpCodes.Ldarg_0); // BufferWriterBase
			il.Emit(OpCodes.Ldc_I4_S, memberCount);
			il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(NumericSerializers),
				nameof(NumericSerializers.WriteUIntNullableMemberCount), typeof(BufferWriterBase), typeof(uint)));
			il.Emit(OpCodes.Nop);

			il.MarkLabel(labelEndOfCode);
		}

		private static void WriteRootObjectMember(MemberInfo member, Type containerType, ILGenerator il)
		{
			var prop = member as PropertyInfo;
			var field = member as FieldInfo;

			Type memberType;
			if (prop != null)
			{
				memberType = prop.PropertyType;
			}
			else if (field != null)
			{
				memberType = field.FieldType;
			}
			else
			{
				return;
			}
			var basicInfo = BoisTypeCache.GetBasicType(memberType);

			if (basicInfo.KnownType != EnBasicKnownType.Unknown)
			{
				WriteRootObjectBasicMember(memberType, basicInfo, prop, field, containerType, il);
			}
			else
			{
				var complexTypeInfo = BoisTypeCache.GetComplexTypeUnCached(memberType);
				WriteRootObjectComplexMember(memberType, complexTypeInfo, prop, field, containerType, il);
			}
		}

		private static void WriteRootObjectComplexMember(Type memberType, BoisComplexTypeInfo complexTypeInfo, PropertyInfo prop, FieldInfo field, Type containerType, ILGenerator il)
		{
			switch (complexTypeInfo.ComplexKnownType)
			{
				case EnComplexKnownType.Collection:
					EmitGenerator.WriteCollection(prop, field, null, containerType, il, complexTypeInfo.IsNullable);
					break;

				case EnComplexKnownType.Dictionary:
					EmitGenerator.WriteDictionary(prop, field, null, containerType, il, complexTypeInfo.IsNullable);
					break;

				case EnComplexKnownType.UnknownArray:
					EmitGenerator.WriteUnknownArray(prop, field, null, containerType, il, complexTypeInfo.IsNullable);
					break;

				case EnComplexKnownType.NameValueColl:
					EmitGenerator.WriteNameValueColl(prop, field, null, il, complexTypeInfo.IsNullable);
					break;

				case EnComplexKnownType.ISet:
					EmitGenerator.WriteISet(prop, field, null, containerType, il, complexTypeInfo.IsNullable);
					break;

				case EnComplexKnownType.Unknown:
				default:
					EmitGenerator.WriteUnknownComplexTypeCall(memberType, prop, field, il, containerType, complexTypeInfo);
					return;
			}
		}

		private static void WriteRootObjectBasicMember(Type memberType, BoisBasicTypeInfo basicInfo, PropertyInfo prop, FieldInfo field, Type containerType, ILGenerator il, Func<Type> valueLoader = null)
		{
			switch (basicInfo.KnownType)
			{
				case EnBasicKnownType.String:
					EmitGenerator.WriteString(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Bool:
					EmitGenerator.WriteBool(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int16:
					EmitGenerator.WriteInt16(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int32:
					EmitGenerator.WriteInt32(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int64:
					EmitGenerator.WriteInt64(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt16:
					EmitGenerator.WriteUInt16(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt32:
					EmitGenerator.WriteUInt32(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt64:
					EmitGenerator.WriteUInt64(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Double:
					EmitGenerator.WriteDouble(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Decimal:
					EmitGenerator.WriteDecimal(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Single:
					EmitGenerator.WriteFloat(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Byte:
					EmitGenerator.WriteByte(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.SByte:
					EmitGenerator.WriteSByte(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTime:
					EmitGenerator.WriteDateTime(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTimeOffset:
					EmitGenerator.WriteDateTimeOffset(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

#if NET6_0_OR_GREATER
				case EnBasicKnownType.DateOnly:
					EmitGenerator.WriteDateOnly(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeOnly:
					EmitGenerator.WriteTimeOnly(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;
#endif

				case EnBasicKnownType.ByteArray:
					EmitGenerator.WriteByteArray(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.KnownTypeArray:
					EmitGenerator.WriteKnownTypeArray(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Enum:
					EmitGenerator.WriteEnum(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeSpan:
					EmitGenerator.WriteTimeSpan(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Char:
					EmitGenerator.WriteChar(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Guid:
					EmitGenerator.WriteGuid(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Color:
					EmitGenerator.WriteColor(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DbNull:
					EmitGenerator.WriteDbNull(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Uri:
					EmitGenerator.WriteUri(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Version:
					EmitGenerator.WriteVersion(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataTable:
					EmitGenerator.WriteDataTable(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataSet:
					EmitGenerator.WriteDataSet(prop, field, valueLoader, containerType, il, basicInfo.IsNullable);
					break;

				default:
				case EnBasicKnownType.Unknown:
					return;
			}
		}

		internal static void WriteBasicTypeDirectly(Type containerType, ILGenerator il, BoisBasicTypeInfo keyTypeBasicInfo, Func<Type> valueLoader)
		{
			switch (keyTypeBasicInfo.KnownType)
			{
				case EnBasicKnownType.String:
					EmitGenerator.WriteString(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Bool:
					EmitGenerator.WriteBool(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int16:
					EmitGenerator.WriteInt16(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int32:
					EmitGenerator.WriteInt32(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int64:
					EmitGenerator.WriteInt64(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt16:
					EmitGenerator.WriteUInt16(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt32:
					EmitGenerator.WriteUInt32(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt64:
					EmitGenerator.WriteUInt64(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Double:
					EmitGenerator.WriteDouble(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Decimal:
					EmitGenerator.WriteDecimal(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Single:
					EmitGenerator.WriteFloat(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Byte:
					EmitGenerator.WriteByte(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.SByte:
					EmitGenerator.WriteSByte(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTime:
					EmitGenerator.WriteDateTime(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTimeOffset:
					EmitGenerator.WriteDateTimeOffset(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateOnly:
					EmitGenerator.WriteDateTimeOffset(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeOnly:
					EmitGenerator.WriteDateTimeOffset(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.KnownTypeArray:
					EmitGenerator.WriteKnownTypeArray(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.ByteArray:
					EmitGenerator.WriteByteArray(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Enum:
					EmitGenerator.WriteEnum(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeSpan:
					EmitGenerator.WriteTimeSpan(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Char:
					EmitGenerator.WriteChar(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Guid:
					EmitGenerator.WriteGuid(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Color:
					EmitGenerator.WriteColor(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DbNull:
					EmitGenerator.WriteDbNull(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Uri:
					EmitGenerator.WriteUri(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Version:
					EmitGenerator.WriteVersion(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataTable:
					EmitGenerator.WriteDataTable(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataSet:
					EmitGenerator.WriteDataSet(null, null, valueLoader, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Unknown:
				default:
					throw new ArgumentOutOfRangeException("keyTypeBasicInfo.KnownType");
			}
		}


		/// <summary>
		/// The input is Object and should be casted to the original type
		/// </summary>
		private static void ComputeWriterTypeCast_Obsolete_Stloc_0(ILGenerator il, Type type)
		{
			il.Emit(OpCodes.Ldarg_1); // instance
			il.Emit(OpCodes.Castclass, type); // cast

			il.DeclareLocal(type);
			il.Emit(OpCodes.Stloc_0);
		}

#if EmitAssemblyOut && !NETCOREAPP
		private static TypeBuilder _outReaderModule = null;
		private static string _readerAssemblyName;
		private static AssemblyBuilder _outReaderAssemblyBuilder = null;
		private static TypeBuilder _outReaderProgrammClass;

		public static ComputeResult ComputeReaderSaveAss(Type type, BoisComplexTypeInfo typeInfo, bool outputAssembly = true, Action<MethodInfo> beforeMehodBody = null)
		{
			var saveAssembly = _outReaderModule == null;

			if (_outReaderModule == null)
			{
				_readerAssemblyName = GetTypeMethodName(type, false) + ".exe";

				_outReaderAssemblyBuilder = AppDomain.CurrentDomain.DefineDynamicAssembly(
					name: new AssemblyName(_readerAssemblyName),
					access: AssemblyBuilderAccess.RunAndSave);

				var moduleBuilder = _outReaderAssemblyBuilder.DefineDynamicModule(_readerAssemblyName);

				_outReaderProgrammClass = moduleBuilder.DefineType("Program", TypeAttributes.Public);
				_outReaderModule = _outReaderProgrammClass;

				var mainMethod = _outReaderProgrammClass.DefineMethod(name: "Main",
					attributes: MethodAttributes.Public | MethodAttributes.Static,
					returnType: null,
					parameterTypes: new Type[] { typeof(string[]) });

				var mailIl = mainMethod.GetILGenerator();
				mainMethod.InitLocals = true;
				mailIl.DeclareLocal(typeof(string));

				mailIl.Emit(OpCodes.Ldstr, "Hello World!");
				mailIl.Emit(OpCodes.Stloc_0);
				mailIl.Emit(OpCodes.Ldloc_0);
				mailIl.Emit(OpCodes.Call, (typeof(Console)).GetMethod("WriteLine", new Type[] { typeof(string) }));
				mailIl.Emit(OpCodes.Call, (typeof(Console)).GetMethod("ReadKey", new Type[0]));
				mailIl.Emit(OpCodes.Pop);
				mailIl.Emit(OpCodes.Ret);
			}
			else
			{
				_outReaderProgrammClass = _outReaderModule;
			}


			var ilMethod = _outReaderProgrammClass.DefineMethod(
				name: GetTypeMethodName(type, serialize: false),
				attributes: MethodAttributes.Public | MethodAttributes.Static,
				returnType: type,
				// Arg0: BufferWriterBase, Arg1: Encoding
				parameterTypes: new[] { typeof(BufferReaderBase).MakeByRefType(), typeof(Encoding) });

			ilMethod.DefineParameter(1, ParameterAttributes.None, "reader");
			ilMethod.DefineParameter(2, ParameterAttributes.None, "encoding");

			// this call is usefull for Recursive Methods
			beforeMehodBody?.Invoke(ilMethod);

			var il = ilMethod.GetILGenerator();

			if (typeInfo.ComplexKnownType == EnComplexKnownType.Unknown)
			{
				var instanceVar = ComputeReaderTypeCreation(il, type);
				ComputeReader(il, type, typeInfo);

				// never forget
				il.LoadLocalValue(instanceVar);
				il.Emit(OpCodes.Ret);
			}
			else
			{
				// root object should return the instance variable
				ComputeReader(il, type, typeInfo);
			}


			if (saveAssembly && outputAssembly)
			{
				var generatedType = SaveAssemblyOutput_Reader();

				var delegateType = typeof(DeserializeDelegate<,>).MakeGenericType(type, typeof(BufferReaderBase));
				var readerDelegate = generatedType.GetMethod(ilMethod.Name).CreateDelegate(delegateType);

				return new ComputeResult()
				{
					Method = ilMethod,
					Delegate = readerDelegate
				};
			}

			return new ComputeResult()
			{
				Method = ilMethod,
				Delegate = null
			};
		}

		public static Type SaveAssemblyOutput_Reader()
		{
			var generatedType = _outReaderProgrammClass.CreateType();
			_outReaderAssemblyBuilder.SetEntryPoint(((Type)_outReaderProgrammClass).GetMethod("Main"));
			_outReaderAssemblyBuilder.Save(_readerAssemblyName);
			return generatedType;
		}
#endif

		public static ComputeResult ComputeReader(Type type, BoisComplexTypeInfo typeInfo, Action<DynamicMethod> beforeMehodBody = null, Module containerModule = null, Type readerType = null)
		{
			readerType ??= typeof(BufferReaderBase);
			Module module = null;
			if (containerModule == null)
				module = typeof(BoisSerializer).Module;
			else
				module = containerModule;

			var ilMethod = new DynamicMethod(
			   name: GetTypeMethodName(type, serialize: false),
			   returnType: type,
			   // Arg0: BufferWriterBase, Arg1: Encoding
			   parameterTypes: new[] { readerType.MakeByRefType(), typeof(Encoding) },
			   m: module,
			   skipVisibility: true);
#if NetFX || NETFRAMEWORK || NETSTANDARD || NET5_0_OR_GREATER || NETCOREAPP2_2_OR_GREATER
			ilMethod.DefineParameter(1, ParameterAttributes.None, "reader");
			ilMethod.DefineParameter(2, ParameterAttributes.None, "encoding");
#endif

			// this call is usefull for Recursive Methods
			beforeMehodBody?.Invoke(ilMethod);

			// the il generator
			var il = ilMethod.GetILGenerator();

			var previousReaderType = EmitGenerator.SetCurrentReaderType(readerType);
			try
			{
				if (typeInfo.ComplexKnownType == EnComplexKnownType.Unknown)
				{
					var instanceVar = ComputeReaderTypeCreation(il, type);
					ComputeReader(il, type, typeInfo);

					// never forget
					il.LoadLocalValue(instanceVar);
					il.Emit(OpCodes.Ret);
				}
				else
				{
					// root object should return the instance variable
					ComputeReader(il, type, typeInfo);
				}
			}
			finally
			{
				EmitGenerator.SetCurrentReaderType(previousReaderType);
			}

			var delegateType = typeof(DeserializeDelegate<,>).MakeGenericType(type, readerType);

			// the serializer method is ready
			var readerDelegate = ilMethod.CreateDelegate(delegateType);
			return new ComputeResult()
			{
				Method = ilMethod,
				Delegate = readerDelegate
			};
		}


		private static LocalBuilder ComputeReaderTypeCreation(ILGenerator il, Type type)
		{
			var constructor = type.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, Type.DefaultBinder,
				Type.EmptyTypes, null);
			if (constructor == null)
			{
				// is it struct?
				if (!type.IsClass && type.IsValueType)
				{
					var structVariable = il.DeclareLocal(type);
					il.Emit(OpCodes.Ldloca_S, 0);
					il.Emit(OpCodes.Initobj, type);

					return structVariable;
				}
				throw new InvalidDataException($"Type '{type}' doesn't have a constructor with empty parameters");
			}


			// stored as first local variable
			var instanceVariable = il.DeclareLocal(type);
			il.Emit(OpCodes.Newobj, constructor);
			il.Emit(OpCodes.Stloc_0);

			return instanceVariable;
		}

		/// <returns>The instance variable</returns>
		private static void ComputeReader(ILGenerator il, Type type, BoisComplexTypeInfo typeInfo)
		{
			switch (typeInfo.ComplexKnownType)
			{
				case EnComplexKnownType.Collection:
					EmitGenerator.ReadRootCollection(type, typeInfo, il);
					break;

				case EnComplexKnownType.Dictionary:
					EmitGenerator.ReadRootDictionary(type, typeInfo, il);
					break;

				case EnComplexKnownType.UnknownArray:
					EmitGenerator.ReadRootUnknownArray(type, typeInfo, il);
					break;

				case EnComplexKnownType.NameValueColl:
					EmitGenerator.ReadRootNameValueColl(type, typeInfo, il);
					break;

				case EnComplexKnownType.ISet:
					EmitGenerator.ReadRootISet(type, typeInfo, il);
					break;

				case EnComplexKnownType.Unknown:
				default:
					ReadRootObject(il, type, typeInfo);
					break;
			}
		}


		private static void ReadRootObject(ILGenerator il, Type type, BoisComplexTypeInfo typeInfo)
		{
			if (typeInfo.VersionedLevel != null)
			{
				// chosen here, while generating code, so normal types get exactly the code they always got
				ReadVersionedObject(il, type, typeInfo);
				return;
			}

			if (typeInfo.Members == null || typeInfo.Members.Length == 0)
			{
				// no mmeber
				return;
			}

			var variableCache = new SharedVariables(il);

			ReadRootObjectMembersCount(il, type, variableCache);

			foreach (var member in typeInfo.Members)
			{
				ReadRootObjectMember(member, type, il, variableCache);
			}
		}

		/// <summary>
		/// A versioned type. The instance is already created (local 0), so slots missing from the data keep the
		/// constructor's values.
		/// <code>
		/// switch (VersionedReader.ReadPrefix(ref reader, slotCount, allowNull, typeName, out var value))
		/// {
		///     case PrefixNull: return null;
		///     case PrefixMemberCount:   // today's format, value is the member count, member i is flat slot i
		///         if (value &lt; 1) break; read flat slot 1;
		///         if (value &lt; 2) break; read flat slot 2; ...
		///         break;
		///     case PrefixSize:          // versioned, value is the object's size
		///         var end = (long)reader.Position + value;
		///         // with a versioned base class, its block comes first (see EmitReadVersionedLevel)
		///         if (reader.Position &lt; end) read slot 1, and so on;
		///         if (reader.Position != end) VersionedReader.SkipTo(ref reader, end, typeName);   // slots from a newer version
		///         break;
		/// }
		/// </code>
		/// Position is called on the concrete reader type, so the JIT calls it directly instead of through generic code.
		/// </summary>
		private static void ReadVersionedObject(ILGenerator il, Type type, BoisComplexTypeInfo typeInfo)
		{
			var variableCache = new SharedVariables(il);
			var level = typeInfo.VersionedLevel;
			var slots = level.FlatSlots;
			var typeName = BoisContractInfo.TypeName(type);
			var readerType = EmitGenerator.ResolveBufferType(typeof(BufferReaderBase));

			if (readerType == typeof(Salar.BinaryBuffers.Compatibility.StreamBufferReader))
			{
				// it can't tell its position, which versioned data needs to find where each object ends
				// CODE-FOR: throw VersionedReader.NoPosition(null, typeName);
				il.Emit(OpCodes.Ldnull);
				il.Emit(OpCodes.Ldstr, typeName);
				il.Emit(OpCodes.Call, typeof(VersionedReader).GetMethod(nameof(VersionedReader.NoPosition), BindingFlags.Static | BindingFlags.NonPublic));
				il.Emit(OpCodes.Throw);
				return;
			}

			var format = il.DeclareLocal(typeof(int));
			var value = il.DeclareLocal(typeof(int));
			var end = il.DeclareLocal(typeof(long));
			var labelMemberCount = il.DefineLabel();
			var labelSize = il.DefineLabel();
			var labelEnd = il.DefineLabel();

			// CODE-FOR: format = VersionedReader.ReadPrefix(ref reader, slotCount, allowNull, typeName, out value);
			il.Emit(OpCodes.Ldarg_0); // reader
			il.Emit(OpCodes.Ldc_I4, slots.Length);
			il.Emit(type.IsValueType ? OpCodes.Ldc_I4_0 : OpCodes.Ldc_I4_1);
			il.Emit(OpCodes.Ldstr, typeName);
			il.LoadLocalAddress(value);
			il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(VersionedReader),
				nameof(VersionedReader.ReadPrefix), typeof(BufferReaderBase), typeof(int), typeof(bool), typeof(string), typeof(int)));
			il.StoreLocal(format);

			il.LoadLocalValue(format);
			il.Emit(OpCodes.Ldc_I4, VersionedReader.PrefixSize);
			il.Emit(OpCodes.Beq, labelSize);

			il.LoadLocalValue(format);
			il.Emit(OpCodes.Ldc_I4, VersionedReader.PrefixMemberCount);
			il.Emit(OpCodes.Beq, labelMemberCount);

			// CODE-FOR: return null; (ReadPrefix throws instead for structs)
			if (type.IsValueType)
			{
				il.Emit(OpCodes.Br, labelEnd);
			}
			else
			{
				il.Emit(OpCodes.Ldnull);
				il.Emit(OpCodes.Ret);
			}

			// today's format: value is the member count
			il.MarkLabel(labelMemberCount);
			for (var i = 0; i < slots.Length; i++)
			{
				// CODE-FOR: if (value < slot) goto end;
				il.LoadLocalValue(value);
				il.Emit(OpCodes.Ldc_I4, i + 1);
				il.Emit(OpCodes.Blt, labelEnd);

				ReadVersionedSlot(il, type, slots[i], variableCache);
			}
			il.Emit(OpCodes.Br, labelEnd);

			// versioned: value is the object's size
			il.MarkLabel(labelSize);

			// CODE-FOR: end = (long)reader.Position + value;
			EmitReaderPosition(il, readerType);
			il.LoadLocalValue(value);
			il.Emit(OpCodes.Conv_I8);
			il.Emit(OpCodes.Add);
			il.StoreLocal(end);

			EmitReadVersionedLevel(il, type, level, end, readerType, variableCache);

			il.MarkLabel(labelEnd);
		}

		/// <summary>
		/// The slots of one versioned class, up to <paramref name="end"/>. A versioned base class's block comes first:
		/// <code>
		/// if (reader.Position &lt; end)
		/// {
		///     var baseEnd = VersionedReader.ReadBlockEnd(ref reader, baseTypeName);   // must be a size
		///     read the base class's slots up to baseEnd, the same way;
		/// }
		/// if (reader.Position &lt; end) read slot 1, and so on;
		/// if (reader.Position != end) VersionedReader.SkipTo(ref reader, end, typeName);   // slots from a newer version
		/// </code>
		/// </summary>
		private static void EmitReadVersionedLevel(ILGenerator il, Type type, VersionedLevel level, LocalBuilder end,
			Type readerType, SharedVariables variableCache)
		{
			var labelSkipRest = il.DefineLabel();
			var labelDone = il.DefineLabel();

			if (level.Base != null)
			{
				// CODE-FOR: if (reader.Position >= end) goto skipRest;
				EmitReaderPosition(il, readerType);
				il.LoadLocalValue(end);
				il.Emit(OpCodes.Bge, labelSkipRest);

				// CODE-FOR: var baseEnd = VersionedReader.ReadBlockEnd(ref reader, baseTypeName);
				var baseEnd = il.DeclareLocal(typeof(long));
				il.Emit(OpCodes.Ldarg_0); // reader
				il.Emit(OpCodes.Ldstr, level.Base.TypeName);
				il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(VersionedReader),
					nameof(VersionedReader.ReadBlockEnd), typeof(BufferReaderBase), typeof(string)));
				il.StoreLocal(baseEnd);

				EmitReadVersionedLevel(il, type, level.Base, baseEnd, readerType, variableCache);
			}

			foreach (var slot in level.Slots)
			{
				// CODE-FOR: if (reader.Position >= end) goto skipRest;
				EmitReaderPosition(il, readerType);
				il.LoadLocalValue(end);
				il.Emit(OpCodes.Bge, labelSkipRest);

				ReadVersionedSlot(il, type, slot, variableCache);
			}

			// CODE-FOR: if (reader.Position != end) VersionedReader.SkipTo(ref reader, end, typeName);
			il.MarkLabel(labelSkipRest);
			EmitReaderPosition(il, readerType);
			il.LoadLocalValue(end);
			il.Emit(OpCodes.Beq, labelDone);

			il.Emit(OpCodes.Ldarg_0); // reader
			il.LoadLocalValue(end);
			il.Emit(OpCodes.Ldstr, level.TypeName);
			il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(VersionedReader),
				nameof(VersionedReader.SkipTo), typeof(BufferReaderBase), typeof(long), typeof(string)));

			il.MarkLabel(labelDone);
		}

		/// <summary>
		/// CODE-FOR: (long)reader.Position
		/// </summary>
		private static void EmitReaderPosition(ILGenerator il, Type readerType)
		{
			il.Emit(OpCodes.Ldarg_0); // reader
			il.Emit(OpCodes.Constrained, readerType);
			il.Emit(OpCodes.Callvirt, typeof(IBufferReader).GetProperty(nameof(IBufferReader.Position)).GetMethod);
			il.Emit(OpCodes.Conv_I8);
		}

		private static void ReadVersionedSlot(ILGenerator il, Type type, VersionedSlot slot, SharedVariables variableCache)
		{
			if (slot.Member != null)
			{
				ReadRootObjectMember((MemberInfo)slot.Member.Source, type, il, variableCache);
				return;
			}

			// CODE-FOR: VersionedSkipper.Skip(ref reader, skipId, encoding);
			var skipId = VersionedSkipper.Register(((BoisReservedAttribute)slot.Reservation.Source).Type);
			il.Emit(OpCodes.Ldarg_0); // reader
			il.Emit(OpCodes.Ldc_I4, skipId);
			il.Emit(OpCodes.Ldarg_1); // Encoding
			il.Emit(OpCodes.Call, EmitGenerator.GetGenericWriterMethod(typeof(VersionedSkipper),
				nameof(VersionedSkipper.Skip), typeof(BufferReaderBase), typeof(int), typeof(Encoding)));
		}

		private static void ReadRootObjectMembersCount(ILGenerator il, Type type, SharedVariables variableCache)
		{
			if (type.IsExplicitStruct())
			{
				// member count is not written for structs
				return;
			}

			var notNull = il.DefineLabel();
			// CODE-FOR: if (!NumericSerializers.ReadVarUInt32Nullable(reader).HasValue)

			var readCountMethod = EmitGenerator.GetGenericWriterMethod(typeof(NumericSerializers),
				nameof(NumericSerializers.ReadVarUInt32Nullable), new[] { typeof(BufferReaderBase) });

			var memberCount_shared = variableCache.GetOrAdd(typeof(uint?));
			il.Emit(OpCodes.Ldarg_0); // BufferReaderBase
			il.Emit(OpCodes.Call, readCountMethod);
			il.StoreLocal(memberCount_shared);

			il.LoadLocalAddress(memberCount_shared);
			// ReSharper disable once PossibleNullReferenceException
			il.Emit(OpCodes.Call, typeof(uint?).GetProperty(nameof(Nullable<uint>.HasValue)).GetGetMethod());
			il.Emit(OpCodes.Brtrue_S, notNull);


			// CODE-FOR: return default(struct);
			// CODE-FOR: return null;
			if (type.IsExplicitStruct())
			{
				var defaultInstance = il.DeclareLocal(type);
				il.LoadLocalAddress(defaultInstance);
				il.Emit(OpCodes.Initobj, type);
				il.LoadLocalValue(defaultInstance);
				il.Emit(OpCodes.Ret);
			}
			else
			{
				il.Emit(OpCodes.Ldnull);
				il.Emit(OpCodes.Ret);
			}

			il.MarkLabel(notNull);


			variableCache.ReturnVariable(memberCount_shared);
		}

		private static void ReadRootObjectMember(MemberInfo member, Type containerType, ILGenerator il, SharedVariables variableCache)
		{
			var prop = member as PropertyInfo;
			var field = member as FieldInfo;

			Type memberType;
			if (prop != null)
			{
				memberType = prop.PropertyType;
			}
			else if (field != null)
			{
				memberType = field.FieldType;
			}
			else
			{
				return;
			}

			var basicInfo = BoisTypeCache.GetBasicType(memberType);

			if (basicInfo.KnownType != EnBasicKnownType.Unknown)
			{
				ReadRootObjectBasicMember(memberType, basicInfo, prop, field, containerType, il, variableCache);
			}
			else
			{
				var complexTypeInfo = BoisTypeCache.GetComplexTypeUnCached(memberType);
				ReadRootObjectComplexMember(memberType, complexTypeInfo, prop, field, containerType, il, variableCache);
			}
		}

		private static void ReadRootObjectComplexMember(Type memberType, BoisComplexTypeInfo complexTypeInfo, PropertyInfo prop, FieldInfo field, Type containerType, ILGenerator il, SharedVariables variableCache)
		{
			switch (complexTypeInfo.ComplexKnownType)
			{
				case EnComplexKnownType.Collection:
				case EnComplexKnownType.ISet:
					EmitGenerator.ReadGenericCollection(prop, field, null, containerType, il, complexTypeInfo.IsNullable, variableCache);
					break;

				case EnComplexKnownType.Dictionary:
					EmitGenerator.ReadDictionary(prop, field, null, containerType, il, complexTypeInfo.IsNullable, variableCache);
					break;

				case EnComplexKnownType.UnknownArray:
					EmitGenerator.ReadUnknownArray(prop, field, null, containerType, il, complexTypeInfo.IsNullable, variableCache);
					break;

				case EnComplexKnownType.NameValueColl:
					EmitGenerator.ReadNameValueColl(prop, field, null, containerType, il, complexTypeInfo.IsNullable, variableCache);
					break;

				case EnComplexKnownType.Unknown:
				default:
					EmitGenerator.ReadUnknownComplexTypeCall(memberType, prop, field, containerType, il, complexTypeInfo);
					return;
			}
		}

		private static void ReadRootObjectBasicMember(Type memberType, BoisBasicTypeInfo basicInfo, PropertyInfo prop, FieldInfo field, Type containerType, ILGenerator il, SharedVariables variableCache)
		{
			switch (basicInfo.KnownType)
			{
				case EnBasicKnownType.String:
					EmitGenerator.ReadString(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Bool:
					EmitGenerator.ReadBool(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int16:
					EmitGenerator.ReadInt16(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int32:
					EmitGenerator.ReadInt32(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int64:
					EmitGenerator.ReadInt64(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt16:
					EmitGenerator.ReadUInt16(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt32:
					EmitGenerator.ReadUInt32(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt64:
					EmitGenerator.ReadUInt64(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Double:
					EmitGenerator.ReadDouble(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Decimal:
					EmitGenerator.ReadDecimal(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Single:
					EmitGenerator.ReadFloat(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Byte:
					EmitGenerator.ReadByte(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.SByte:
					EmitGenerator.ReadSByte(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTime:
					EmitGenerator.ReadDateTime(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTimeOffset:
					EmitGenerator.ReadDateTimeOffset(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

#if NET6_0_OR_GREATER
				case EnBasicKnownType.DateOnly:
					EmitGenerator.ReadDateOnly(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeOnly:
					EmitGenerator.ReadTimeOnly(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;
#endif

				case EnBasicKnownType.KnownTypeArray:
					EmitGenerator.ReadUnknownArray(prop, field, null, containerType, il, basicInfo.IsNullable, variableCache);
					break;

				case EnBasicKnownType.ByteArray:
					EmitGenerator.ReadByteArray(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Enum:
					EmitGenerator.ReadEnum(prop, field, null, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeSpan:
					EmitGenerator.ReadTimeSpan(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Char:
					EmitGenerator.ReadChar(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Guid:
					EmitGenerator.ReadGuid(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Color:
					EmitGenerator.ReadColor(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DbNull:
					EmitGenerator.ReadDbNull(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Uri:
					EmitGenerator.ReadUri(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.Version:
					EmitGenerator.ReadVersion(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataTable:
					EmitGenerator.ReadDataTable(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataSet:
					EmitGenerator.ReadDataSet(prop, field, null, containerType, il, basicInfo.IsNullable);
					break;

				default:
				case EnBasicKnownType.Unknown:
					return;
			}
		}

		internal static void ReadBasicTypeDirectly(ILGenerator il, Type containerType, BoisBasicTypeInfo keyTypeBasicInfo, Action valueSetter)
		{
			switch (keyTypeBasicInfo.KnownType)
			{
				case EnBasicKnownType.String:
					EmitGenerator.ReadString(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Bool:
					EmitGenerator.ReadBool(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int16:
					EmitGenerator.ReadInt16(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int32:
					EmitGenerator.ReadInt32(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Int64:
					EmitGenerator.ReadInt64(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt16:
					EmitGenerator.ReadUInt16(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt32:
					EmitGenerator.ReadUInt32(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.UInt64:
					EmitGenerator.ReadUInt64(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Double:
					EmitGenerator.ReadDouble(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Decimal:
					EmitGenerator.ReadDecimal(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Single:
					EmitGenerator.ReadFloat(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Byte:
					EmitGenerator.ReadByte(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.SByte:
					EmitGenerator.ReadSByte(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTime:
					EmitGenerator.ReadDateTime(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateTimeOffset:
					EmitGenerator.ReadDateTimeOffset(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DateOnly:
					EmitGenerator.ReadDateTimeOffset(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeOnly:
					EmitGenerator.ReadDateTimeOffset(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.KnownTypeArray:
					//EmitGenerator.ReadKnownTypeArray(null, null, valueSetter, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.ByteArray:
					EmitGenerator.ReadByteArray(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Enum:
					EmitGenerator.ReadEnum(null, null, valueSetter, containerType, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.TimeSpan:
					EmitGenerator.ReadTimeSpan(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Char:
					EmitGenerator.ReadChar(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Guid:
					EmitGenerator.ReadGuid(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Color:
					EmitGenerator.ReadColor(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DbNull:
					EmitGenerator.ReadDbNull(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Uri:
					EmitGenerator.ReadUri(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Version:
					EmitGenerator.ReadVersion(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataTable:
					EmitGenerator.ReadDataTable(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.DataSet:
					EmitGenerator.ReadDataSet(null, null, valueSetter, containerType, il, keyTypeBasicInfo.IsNullable);
					break;

				case EnBasicKnownType.Unknown:
				default:
					throw new ArgumentOutOfRangeException("keyTypeBasicInfo.KnownType");
			}
		}


		#region MemoryStream
		internal delegate BinaryBufferReader GetBufferReaderFromMemoryStream(MemoryStream mem);

		internal static GetBufferReaderFromMemoryStream ComputeBufferReaderFromMemoryStream()
		{
			var module = typeof(BoisSerializer).Module;

			var ilMethod = new DynamicMethod(
				name: GetTypeMethodName("memstreamreader"),
				returnType: typeof(BinaryBufferReader),
				// Arg0: MemoryStream
				parameterTypes: new[] { typeof(MemoryStream) },
				m: module,
				skipVisibility: true);
			ilMethod.DefineParameter(1, ParameterAttributes.None, "mem");

			// the il generator
			var il = ilMethod.GetILGenerator();

			ComputeGetBufferReaderForMemoryStream(il);

			// the serializer method is ready
			return (GetBufferReaderFromMemoryStream)ilMethod.CreateDelegate(typeof(GetBufferReaderFromMemoryStream));

			static void ComputeGetBufferReaderForMemoryStream(ILGenerator il)
			{
				var memType = typeof(MemoryStream);
				il.Emit(OpCodes.Ldarg_0);
				il.Emit(OpCodes.Ldfld, memType.GetField("_buffer", BindingFlags.NonPublic | BindingFlags.Instance));
				il.Emit(OpCodes.Ldarg_0);
				il.Emit(OpCodes.Ldfld, memType.GetField("_origin", BindingFlags.NonPublic | BindingFlags.Instance));
				il.Emit(OpCodes.Ldarg_0);
				il.Emit(OpCodes.Ldfld, memType.GetField("_length", BindingFlags.NonPublic | BindingFlags.Instance));
				il.Emit(OpCodes.Ldarg_0);
				il.Emit(OpCodes.Ldfld, memType.GetField("_origin", BindingFlags.NonPublic | BindingFlags.Instance));
				il.Emit(OpCodes.Sub);
				il.Emit(OpCodes.Newobj, typeof(BinaryBufferReader).GetConstructor(new[] { typeof(byte[]), typeof(int), typeof(int) }));
				// never forget
				il.Emit(OpCodes.Ret);
			}
		}
		#endregion
	}
}
