Salar.Bois is the most compact, extermly fast binary serializer for .Net Standard, .NET Code and .NET Framework.

* No compression is done, the high compact ratio is the result of Bois format.
* No configuration.
* No change to your classes.
* Compression is provided as a seperate package.

## Why Salar.Bois?
* Because payload size matters. Bois serializer generates the smallest payload size.
* Because speed matters. Both serialization and deserialization are extremely fast.
* Easy to use, `Serialize<T>` and `Deserialize<T>` are all you need.
* No configuration required. No separate schema required. 

## NuGet Packages

[Source code generator package](https://www.nuget.org/packages/Salar.Bois.CodeGen)
```
PM> Install-Package Salar.Bois.CodeGen
```

[Dynamic serializer package](https://www.nuget.org/packages/Salar.Bois)
```
PM> Install-Package Salar.Bois
```

[LZ4 Compression wrapper package](https://www.nuget.org/packages/Salar.Bois.LZ4)
```
PM> Install-Package Salar.Bois.LZ4
```

> Minimum frameworks supported are .NET Framework 4.8 , .NET 6.0 and up to latest .NET 10.0

## Getting Started with Source generator
The `Salar.Bois.CodeGen` package provides the source code generator version of Bois. Instead of using the `BoisSerializer` class at runtime, you declare a static partial class that hosts the read and write methods as static partial methods. The generator creates the method body during compilation.

To use it, add the `Salar.Bois.CodeGen` package to your project and create a static partial class to host your serializer methods. Mark read methods with `[BoisReader]` and write methods with `[BoisWriter]`.

The serializer class must be `partial`, and every generated method must also be `partial`. This is how the compiler connects your method declarations with the generated implementations. If the class or methods are not partial, source generation cannot complete the methods.

Important: source generated partial methods with accessibility require C# 9.0 or later. If your project uses an older C# language version, set `<LangVersion>9.0</LangVersion>` or a newer version in your project file.

You can then call these methods like normal methods. There is no need to create a `BoisSerializer` instance for this generated path.

```csharp
using Salar.BinaryBuffers;
using Salar.Bois.CodeGen;
using System;
using System.IO;
using System.Text;

public static partial class CustomerOrderSerializer
{
	// ... other signatures ...
	
	[BoisReader]
	public static partial CustomerOrder? ReadCustomerOrder(Stream source);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder? order, Stream output);

	[BoisReader]
	public static partial CustomerOrder? ReadCustomerOrder(byte[] buffer, int position, int length);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder? order, byte[] buffer, int position, int length);

	// ... other signatures ...
}
```

Sample usage:
```csharp
using (var file = new FileStream("output.data", FileMode.Create))
{
	CustomerOrderSerializer.WriteCustomerOrder(order, file);
}

using (var file = new FileStream("output.data", FileMode.Open))
{
	var order = CustomerOrderSerializer.ReadCustomerOrder(file);
}
```

You can also use an existing byte array buffer. This is useful when your application already owns the memory and you want to avoid creating an extra stream.

```csharp
var buffer = new byte[4096];

CustomerOrderSerializer.WriteCustomerOrder(order, buffer, 0, buffer.Length);

var restoredOrder = CustomerOrderSerializer.ReadCustomerOrder(buffer, 0, buffer.Length);
```

Generated methods use `BoisCodeGen.DefaultEncoding` when an `Encoding` argument is not supplied. It defaults to UTF-8 and can be configured during application startup.

```csharp
BoisCodeGen.DefaultEncoding = Encoding.UTF8;
```

The generated methods support stream based input and output. They also support buffer reader and buffer writer overloads, byte array overloads, array segment overloads for reading, and byte array overloads with position and length when you want to work directly with an existing buffer.

Method code generation is good for performance because the serializer code is created at compile time. There is no first use cost for building serializers at runtime, and there is no reflection based initialization step before the first serialization call. This also makes the package suitable for NativeAOT, where runtime code generation is not available.

Supported method signatures:

```csharp
using Salar.BinaryBuffers;
using Salar.Bois.CodeGen;
using System;
using System.IO;
using System.Text;

public static partial class CustomerOrderSerializer
{
	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(Stream source);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(Stream source, Encoding encoding);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(BufferReaderBase reader);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(BufferReaderBase reader, Encoding encoding);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(byte[] buffer);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(byte[] buffer, Encoding encoding);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(ArraySegment<byte> bytes);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(ArraySegment<byte> bytes, Encoding encoding);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrderIn(in ArraySegment<byte> bytes);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrderIn(in ArraySegment<byte> bytes, Encoding encoding);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(byte[] buffer, int position, int length);

	[BoisReader]
	public static partial CustomerOrder ReadCustomerOrder(byte[] buffer, int position, int length, Encoding encoding);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder order, Stream output);

	[BoisWriter]
	public static partial void WriteCustomerOrder(Stream output, CustomerOrder order);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder order, Stream output, Encoding encoding);

	[BoisWriter]
	public static partial void WriteCustomerOrder(Stream output, CustomerOrder order, Encoding encoding);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder order, BufferWriterBase writer);

	[BoisWriter]
	public static partial void WriteCustomerOrder(BufferWriterBase writer, CustomerOrder order);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder order, BufferWriterBase writer, Encoding encoding);

	[BoisWriter]
	public static partial void WriteCustomerOrder(BufferWriterBase writer, CustomerOrder order, Encoding encoding);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder order, byte[] buffer, int position, int length);

	[BoisWriter]
	public static partial void WriteCustomerOrder(byte[] buffer, int position, int length, CustomerOrder order);

	[BoisWriter]
	public static partial void WriteCustomerOrder(CustomerOrder order, byte[] buffer, int position, int length, Encoding encoding);

	[BoisWriter]
	public static partial void WriteCustomerOrder(byte[] buffer, int position, int length, CustomerOrder order, Encoding encoding);
}
```

## Getting Started with dynamic BoisSerializer
It is easy to use , just add the package to your project and voila, you can now use it.

All you need to do is to call `Serialize` method.
```csharp
BoisSerializer.Initialize<Person>();
var boisSerializer = new BoisSerializer();

using (var mem = new MemoryStream())
{
	boisSerializer.Serialize(personInstance, mem);

	return mem.ToArray();
}
```
Note: Calling `BoisSerializer.Initialize` is not required at all, but if the performance of application is important to you, it is better to do it at the begining of your application.

Here is the complete example:
```csharp
public class Project
{
	public int ID { get; set; }
	public string Name { get; set; }
	public string Description { get; set; }
	public string ProjectUrl { get; set; }
	public Version Version { get; set; }
}

class Program
{
	static void Main()
	{
		// Initialize is optional, but recommended for better performance
		BoisSerializer.Initialize<Project>();

		var projectInstance = new Project()
		{
			ID = 1,
			Name = "Salar.Bois",
			ProjectUrl = "https://github.com/salarcode/Bois",
			Version = new Version(3, 0, 0, 0),
			Description = "Salar.Bois is a compact, fast and powerful binary serializer for .NET Framework."
		};

		var boisSerializer = new BoisSerializer();

		using (var file = new FileStream("output.data", FileMode.Create))
		{
			boisSerializer.Serialize(projectInstance, file);
		}

		// All done.

		// ...
		// if you want to have more compression using LZ4 wrapper

		var boisLz4Serializer = new BoisLz4Serializer();

		using (var file = new FileStream("output-compressed.data", FileMode.Create))
		{
			boisLz4Serializer.Pickle(projectInstance, file);
		}

	}
}
```
### How to deserialize an object:
```csharp
var boisSerializer = new BoisSerializer();
return boisSerializer.Deserialize<Project>(dataStream);

// and the compressed data
var boisLz4Serializer = new BoisLz4Serializer();
return boisLz4Serializer.Unpickle<Project>(dataStream);
```

## Reading large arrays and strings
When reading, the length of an array, collection, string or byte array is taken from the data before the items are read. To keep memory use predictable, the declared length is validated before the memory is allocated:

* Up to 1024 items (or 64 KB for a string or byte array) are read directly.
* A bigger declared length is accepted if it is within the unverified limit below, or if it fits in the data left in the reader.
* Otherwise an `InvalidDataException` is thrown.

The data left is known when reading from a `byte[]`, a `MemoryStream` or any seekable stream, so those readers have no practical limit. A non-seekable stream (for example a network stream) can't tell how much data is left, so for it the declared length must be within the limit.

The limits are static properties. Set them once, during application startup:

| Property | Default | Applies to |
| --- | --- | --- |
| `MaxUnverifiedCount` | 1,000,000 | The number of items of arrays and collections |
| `MaxUnverifiedByteLength` | 16 MB | The byte length of strings and byte arrays |

```csharp
// dynamic BoisSerializer
BoisSerializer.MaxUnverifiedCount = 5_000_000;
BoisSerializer.MaxUnverifiedByteLength = 64 * 1024 * 1024;

// source generated methods
BoisCodeGen.MaxUnverifiedCount = 5_000_000;
BoisCodeGen.MaxUnverifiedByteLength = 64 * 1024 * 1024;
```

`BoisSerializer` and `BoisCodeGen` are in different packages and have separate values, so set both if your application uses both.

## Defining objects
Nothing special is really required. Just these small easy rules.

* Having parameter-less public constructor.
* Collections/Lists should be generic and implement one of ICollection<>, IList<> or IDictionary<>

## Versioned contracts
Bois doesn't store member names, so data can normally be read only by the same version of the class that wrote it.

A versioned class can change. Mark it with `[BoisContract(Versioned = true)]`, and give each member a number with `[BoisMember(n)]`, starting at 1. You can then add, remove, rename and reorder members, and old and new versions of your app read each other's data.

```csharp
[BoisContract(Versioned = true)]
public class Order
{
	[BoisMember(1)]
	public int Id { get; set; }

	[BoisMember(2)]
	public string Note { get; set; }
}
```

The number identifies the member in the data. Never change a number, and never reuse one.

Versioned classes work the same in `BoisSerializer` and in the source generator, and each reads the other's data. Making a class versioned doesn't change the data of classes that are not versioned.

### Changing a versioned class
* **Add a member:** give it the next unused number. Data from an older version doesn't have it, so the member keeps its initial value. Older apps ignore it.
* **Remove a member:** delete it, and reserve its number with `[BoisReserved(n, typeof(OldType))]`. Use the removed member's exact type: `Guid` and `Guid?` are different types. If the removed member was a versioned class, use `typeof(BoisSkip.Contract)`, and you can delete that class. Older apps read the member as null or its default value. If it was the last member, older apps keep its initial value instead.
* **Rename or reorder members:** nothing to do.
* **Leave a member out:** mark it with `[BoisMember(false)]`.

The `Order` class above, two releases later. `Note` was removed and `Currency` was added:

```csharp
[BoisContract(Versioned = true)]
// was Note
[BoisReserved(2, typeof(string))]
public class Order
{
	[BoisMember(1)]
	public int Id { get; set; }

	// added later. Data from the first release has no currency, so it stays "EUR"
	[BoisMember(3)]
	public string Currency { get; set; } = "EUR";

	// not saved
	[BoisMember(false)]
	public bool IsSelected { get; set; }
}
```

Both releases read each other's data.

### Base classes
A base class with members must be versioned too. Each class numbers its own members, starting at 1:

```csharp
[BoisContract(Versioned = true)]
public class Entity
{
	[BoisMember(1)]
	public int Id { get; set; }

	[BoisMember(2)]
	public DateTime Created { get; set; }
}

[BoisContract(Versioned = true)]
public class Customer : Entity
{
	[BoisMember(1)]
	public string Name { get; set; }

	[BoisMember(2)]
	public string Email { get; set; }
}
```

Each class changes on its own. For example, `Entity` can add a member as number 3, and `Customer` doesn't change.

* A `[BoisReserved]` applies only to the class it is on.
* An overridden member gets its number in the class that declares it first.
* A derived class that isn't marked `Versioned = true` is not versioned, even when its base class is.
* Read data as the class that wrote it. For example, data written as `Customer` can't be read as `Entity`.

### Switching an existing class to versioned
Data saved before the switch can still be read, if the numbers follow the class's current member order.

1. Get the current order:
   ```csharp
   Console.WriteLine(BoisContractInfo.Describe(typeof(Person)));
   // Person (not versioned)
   // 1: First string
   // 2: Last string
   ```
2. Number the members in that order: `First` is 1, `Last` is 2.
3. Release the switch on its own. Add members in a later release, once every app has the versioned class.

For a class with base classes, mark each class that has members as versioned. Data saved before the switch is read with the derived class's members first, then its base class's members. Check that `Describe` lists them in that order.

### Rules
A class that breaks a rule throws `InvalidTypeException` in `BoisSerializer`, and gives a compile error with the source generator.

* Give every saved member a number of 1 or more, or leave it out with `[BoisMember(false)]`. Saved members are public fields, `readonly` ones too, and properties with a setter, even a private or `init` one.
* Properties without a setter are not saved, so don't number them.
* In each class, the numbers go from 1 up with no gaps. A removed member's number is kept with `[BoisReserved]`.
* No number is used twice in the same class.
* A base class with members is versioned too.

### Snapshot test
`BoisContractInfo.Describe` lists a class's numbers. Test its output, so a changed or reused number shows up in code review:

```csharp
[Fact]
public void OrderNumbersDontChange()
{
	Assert.Equal(
		"Order (versioned)\n" +
		"1: Id int\n" +
		"2: reserved string\n" +
		"3: Currency string",
		BoisContractInfo.Describe(typeof(Order)));
}
```

For a class with base classes, it lists each class's members, the top base class first. `BoisContractInfo` is in the `Salar.Bois` package. The source generator writes the same list as a comment in the generated file.

### Limitations
These changes break the data. Reading it throws an error or gives wrong values.

* **Changing a member's type.** Add a new member with a new number instead, and reserve the old one.
* **Adding or removing a versioned base class.**
* **Making a struct versioned.** Data saved before the switch can't be read, and older apps can't read the new data.
* **Numbers that don't follow the old member order, when switching to versioned.** Data saved before the switch is read into the wrong members, with no error.
* **Older apps that still have the non-versioned class.** They can read the new data only if no member was added, the last member was not removed, and the class has no versioned base class.
* **`[BoisMember(n)]` on a base class that non-versioned classes also derive from.** In a non-versioned class, `[BoisMember(n)]` sets the member order. So numbering that base class changes the data of those non-versioned classes.

To recover old data in these cases, keep a copy of the old class (for example `OrderV1`). Read the old data with it, convert it, and save it again.

Other limits:

* **Writers and readers.** Use a `byte[]`, a span, a `Stream`, `BinaryBufferWriter`, `BinarySpanBufferWriter` or `BoisBufferWriter`. Writers and readers that can't tell their position, such as `StreamBufferWriter` and `StreamBufferReader`, throw `NotSupportedException`.
* **Source generator and non-public members.** Private setters, `init` setters and `readonly` fields need .NET 8 or later, or .NET 9 for generic classes. On older targets the generator shows an error for them.
* **Size.** Versioned data is a few bytes bigger: up to 5 more bytes for each object over 63 bytes, and at least 1 more byte for each versioned base class.
* **Speed.** Writing is slower when large objects are nested deeply. For example, a linked list of 1,000 large objects writes about 20 times slower than the same list not versioned. Reading isn't affected.

### Setting
Data declares the size of each versioned object. `BoisSerializer.MaxVersionedObjectLength` and `BoisCodeGen.MaxVersionedObjectLength` set the largest size allowed. The default is `int.MaxValue`, which is safe, because the size is never used to allocate memory.

## Compression
The `BoisLz4Serializer` class is in a separate package called `Salar.Bois.LZ4`. It is provided for anyone looking for more compact serialization. To use it just create a new instance of `BoisLz4Serializer` and to serialize and compress the objects call `Pickle` and to deserialize and uncompress call `Unpickle`.
Please note that `BoisLz4Serializer` -for now- is implemented as a wrapper around [LZ4](https://github.com/MiloszKrajewski/K4os.Compression.LZ4).


## Bois Format
If you are interested to know how Salar.Bois has gain this amazing compact format check out its Bois format wiki page.

[Bois Format Schema](https://github.com/salarcode/Bois/wiki/Bois-Schema-Specs).

## Benchmarks

The benchmarks sourcecode is available. Every elapsed time is calculated for 5000 iteration (v3.0).

Please note that in these tests no configuration required for Bois versus attributes required for Avro, Zero, MsPack and ProtoZBuff. Also Zero required the properties to be virtual.

-Serialization against: ArrayTypes with small data

Serializer | 	Payload Size (bytes)  | Serialization | Deserialization | Format | Note
------------ | ------------ | ------------ | ------------ | ------------ | ------------
Salar.Bois	|	**58**	|	6 ms	|	5 ms	|	Binary 
Salar.Bois.LZ4	|	**59**	|	25 ms	|	6 ms	|	Binary 
Microsoft.Avro	|	87	|	9 ms	|	10 ms	|	Binary 
MessagePack	|	127	|	4 ms	|	4 ms	|	Binary 
MessagePackLZ4	|	125	|	18 ms	|	5 ms	|	Binary 
protobuf-net	|	92	|	7 ms	|	12 ms	|	Binary 
BinaryFormatter	|	458	|	59 ms	|	48 ms	|	Binary 
ZeroFormatter	|	153	|	3 ms	|	1 ms	|	Binary 


-Serialization against: ArrayTypes with big data

Serializer | 	Payload Size (bytes)  | Serialization | Deserialization | Format | Note
------------ | ------------ | ------------ | ------------ | ------------ | ------------
Salar.Bois	|	**1400**	|	70 ms	|	73 ms	|	Binary 
Salar.Bois.LZ4	|	**1342**	|	117 ms	|	75 ms	|	Binary 
Microsoft.Avro	|	1709	|	89 ms	|	119 ms	|	Binary 
MessagePack	|	1951	|	19 ms	|	28 ms	|	Binary 
MessagePackLZ4	|	1593	|	57 ms	|	41 ms	|	Binary 
protobuf-net	|	2161	|	58 ms	|	79 ms	|	Binary 
BinaryFormatter	|	2641	|	52 ms	|	50 ms	|	Binary 
ZeroFormatter	|	2336	|	11 ms	|	1 ms	|	Binary 


-Serialization against: PrimitiveTypes with small data

Serializer | 	Payload Size (bytes)  | Serialization | Deserialization | Format | Note
------------ | ------------ | ------------ | ------------ | ------------ | ------------
Salar.Bois	|	**74**	|	3 ms	|	4 ms	|	Binary 
Salar.Bois.LZ4	|	**75**	|	19 ms	|	5 ms	|	Binary 
Microsoft.Avro	|	77	|	4 ms	|	3 ms	|	Binary 
MessagePack	|	161	|	7 ms	|	3 ms	|	Binary 
MessagePackLZ4	|	173	|	22 ms	|	3 ms	|	Binary 
protobuf-net	|	91	|	6 ms	|	7 ms	|	Binary 
BinaryFormatter	|	671	|	72 ms	|	79 ms	|	Binary 
ZeroFormatter	|	134	|	7 ms	|	0 ms	|	Binary 


-Serialization against: ComplexCollections with small data

Serializer | 	Payload Size (bytes)  | Serialization | Deserialization | Format | Note
------------ | ------------ | ------------ | ------------ | ------------ | ------------
Salar.Bois	|	**82**	|	14 ms	|	23 ms	|	Binary 
Salar.Bois.LZ4	|	**81**	|	30 ms	|	24 ms	|	Binary 
Microsoft.Avro |	- |	- |	- |	Binary 	| Error
MessagePack	|	171	|	27 ms	|	19 ms	|	Binary 
MessagePackLZ4	|	153	|	42 ms	|	21 ms	|	Binary 
protobuf-net	|	150	|	17 ms	|	34 ms	|	Binary 
BinaryFormatter	|	10852	|	636 ms	|	612 ms	|	Binary 
ZeroFormatter |	- |	- |	- |	Binary |    Not supported


-Serialization against: ComplexCollections with big data

Serializer | 	Payload Size (bytes)  | Serialization | Deserialization | Format | Note
------------ | ------------ | ------------ | ------------ | ------------ | ------------
Salar.Bois	|	**10414**	|	356 ms	|	411 ms	|	Binary 
Salar.Bois.LZ4	|	**7628**	|	837 ms	|	483 ms	|	Binary 
Microsoft.Avro |	- |	- |	- |	Binary 	 |   Error
MessagePack	|	11013	|	796 ms	|	301 ms	|	Binary 
MessagePackLZ4	|	7636	|	28 ms	|	390 ms	|	Binary 
protobuf-net	|	14865	|	7 ms	|	265 ms	|	Binary 
BinaryFormatter	|	34751	|	961 ms	|	488 ms	|	Binary 
ZeroFormatter |	- |	- |	- |	Binary |    Not supported

-Serialization against: ComplexContainer Collections

Serializer | 	Payload Size (bytes)  | Serialization | Deserialization | Format | Note
------------ | ------------ | ------------ | ------------ | ------------ | ------------
Salar.Bois	|	**120**	|	9 ms	|	11 ms	|	Binary 
Salar.Bois.LZ4	|	**114**	|	27 ms	|	12 ms	|	Binary 
Microsoft.Avro | - |	- |	- |	Binary | Not supported
MessagePack |	- |	- |	- |	Binary |    Not supported
protobuf-net	|	171	|	14 ms	|	24 ms	|	Binary 
BinaryFormatter	|	7396	|	379 ms	|	475 ms	|	Binary 
ZeroFormatter | - |	- |	- |	Binary |    Not supported


-Serialization against: SpecializedCollections

Serializer | 	Payload Size (bytes)  | Serialization | Deserialization | Format | Note
------------ | ------------ | ------------ | ------------ | ------------ | ------------
Salar.Bois	|	**28**	|	9 ms	|	17 ms	|	Binary 
Salar.Bois.LZ4	|	**29**	|	22 ms	|	17 ms	|	Binary 
Microsoft.Avro | - | - | - | Binary | Invalid Result
MessagePack | - | - | - | Binary | Not supported
MessagePackLZ4 | - | - | - | Binary | Not supported
protobuf-net| - | - | - |	Binary | Not supported
BinaryFormatter	|	2515	|	763 ms	|	285 ms	|	Binary 
ZeroFormatter | - | - | - |	Binary | Not supported
