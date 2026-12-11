using System;
using System.Collections.Generic;
using System.Text;

#nullable enable

/*
 * Salar BOIS (Binary Object Indexed Serialization)
 * by Salar Khalilzadeh
 *
 * https://github.com/salarcode/Bois
 * Mozilla Public License v2
 */
namespace Salar.Bois.Types
{
	// This file is shared by the runtime serializer (Salar.Bois) and the source generator
	// (Salar.Bois.CodeGen.Generator), so both apply exactly the same rules and messages to versioned types.
	// It only knows names and numbers; each side reads them from reflection or Roslyn symbols.

	/// <summary>
	/// A field or property of a versioned type, as found by the serializer.
	/// </summary>
	internal sealed class VersionedMember
	{
		public VersionedMember(string name, string typeName, int slot, bool excluded, bool canWrite, object? source)
		{
			Name = name;
			TypeName = typeName;
			Slot = slot;
			Excluded = excluded;
			CanWrite = canWrite;
			Source = source;
		}

		public string Name { get; }

		/// <summary>The member's type, for <see cref="VersionedContractRules.Describe"/>.</summary>
		public string TypeName { get; }

		/// <summary>The index from <c>[BoisMember(index)]</c>, or -1 when there is none.</summary>
		public int Slot { get; }

		/// <summary>Has <c>[BoisMember(false)]</c>.</summary>
		public bool Excluded { get; }

		/// <summary>A field, readonly or not, or a property with a setter of any accessibility, init-only included.</summary>
		public bool CanWrite { get; }

		/// <summary>The reflection member or Roslyn symbol, used to locate errors.</summary>
		public object? Source { get; }
	}

	/// <summary>
	/// A <c>[BoisReserved(slot, type)]</c> on a versioned class. It applies only to that class's own slots.
	/// </summary>
	internal sealed class VersionedReservation
	{
		public VersionedReservation(int slot, string? typeName, bool typeIsValid, object? source)
		{
			Slot = slot;
			TypeName = typeName;
			TypeIsValid = typeIsValid;
			Source = source;
		}

		public int Slot { get; }

		/// <summary>The reserved type, for messages and <see cref="VersionedContractRules.Describe"/>. Null when it is missing.</summary>
		public string? TypeName { get; }

		public bool TypeIsValid { get; }

		/// <summary>The attribute, used to locate errors.</summary>
		public object? Source { get; }
	}

	/// <summary>
	/// One slot of a valid versioned type: either a member or a reservation.
	/// </summary>
	internal sealed class VersionedSlot
	{
		public VersionedSlot(int slot, VersionedMember? member, VersionedReservation? reservation)
		{
			Slot = slot;
			Member = member;
			Reservation = reservation;
		}

		public int Slot { get; }
		public VersionedMember? Member { get; }
		public VersionedReservation? Reservation { get; }
	}

	/// <summary>
	/// One class of a versioned type's hierarchy: the type itself or one of its base classes, with only the members
	/// and reservations declared on that class.
	/// </summary>
	internal sealed class VersionedClass
	{
		public VersionedClass(string typeName, bool versioned, List<VersionedMember> members, List<VersionedReservation> reservations, object? source)
		{
			TypeName = typeName;
			Versioned = versioned;
			Members = members;
			Reservations = reservations;
			Source = source;
		}

		public string TypeName { get; }

		/// <summary>Has <c>[BoisContract(Versioned = true)]</c> itself.</summary>
		public bool Versioned { get; }

		/// <summary>Members declared on this class. An override belongs to the class that first declares the member.</summary>
		public List<VersionedMember> Members { get; }

		/// <summary>Reservations on this class. Empty for classes that are not versioned.</summary>
		public List<VersionedReservation> Reservations { get; }

		/// <summary>The class, or its contract attribute, used to locate errors.</summary>
		public object? Source { get; }
	}

	/// <summary>
	/// The slots of one versioned class in a hierarchy. Each versioned class numbers its own slots from 1 and is
	/// written as its own size-prefixed block. The block of its versioned base class comes first, inside it.
	/// </summary>
	internal sealed class VersionedLevel
	{
		public VersionedLevel(string typeName, VersionedSlot[] slots, VersionedLevel? baseLevel)
		{
			TypeName = typeName;
			Slots = slots;
			Base = baseLevel;

			var written = slots.Length;
			// a missing slot is null here, which only happens in a type that broke a rule
			while (written > 0 && slots[written - 1]?.Member == null)
				written--;
			WrittenSlotCount = written;

			if (baseLevel == null)
			{
				FlatSlots = slots;
			}
			else
			{
				FlatSlots = new VersionedSlot[slots.Length + baseLevel.FlatSlots.Length];
				Array.Copy(slots, FlatSlots, slots.Length);
				Array.Copy(baseLevel.FlatSlots, 0, FlatSlots, slots.Length, baseLevel.FlatSlots.Length);
			}
		}

		public string TypeName { get; }

		/// <summary>This class's own slots 1..N.</summary>
		public VersionedSlot[] Slots { get; }

		/// <summary>The nearest versioned base class, or null.</summary>
		public VersionedLevel? Base { get; }

		/// <summary>
		/// Slots 1..this many are written: up to the highest slot that is a member. Reserved slots at the end are not
		/// written. Zero for a class with no members of its own, which writes an empty block.
		/// </summary>
		public int WrittenSlotCount { get; }

		/// <summary>
		/// Every slot of the hierarchy in the order of data written before the type became versioned, when the data
		/// had a member count and no blocks: this class's slots, then its base class's slots, down to the top base.
		/// </summary>
		public VersionedSlot[] FlatSlots { get; }
	}

	/// <summary>
	/// A rule a versioned type breaks.
	/// </summary>
	internal sealed class VersionedProblem
	{
		public VersionedProblem(string message, object? source)
		{
			Message = message;
			Source = source;
		}

		public string Message { get; }

		/// <summary>Where the problem is: a member, a reservation, or null for the type itself.</summary>
		public object? Source { get; }

		public override string ToString() => Message;
	}

	internal static class VersionedContractRules
	{
		public static string ReservedOnNonVersionedType(string typeName)
			=> $"Type '{typeName}' has [BoisReserved] but is not versioned. Add [BoisContract(Versioned = true)] or remove [BoisReserved].";

		public static string InvalidContractMessage(string typeName, List<VersionedProblem> problems)
		{
			var message = new StringBuilder();
			message.Append("Type '").Append(typeName).Append("' is not a valid versioned contract:");
			foreach (var problem in problems)
				message.AppendLine().Append("- ").Append(problem.Message);
			return message.ToString();
		}

		public static string NonVersionedBaseWithMembers(string baseName, List<string> memberNames)
			=> $"Base class '{baseName}' is not versioned but has serialized members: {string.Join(", ", memberNames)}. " +
			   "Add [BoisContract(Versioned = true)] to it, or exclude the members with [BoisMember(false)].";

		/// <summary>
		/// Checks a versioned type and builds the slots of each versioned class in its hierarchy. Adds every broken rule
		/// to <paramref name="problems"/>. The result is only valid when no problem was added.
		/// </summary>
		/// <param name="typeName">The versioned type.</param>
		/// <param name="chain">The type itself, then its base classes, nearest first. The first one is versioned.</param>
		/// <param name="problems">Receives the broken rules.</param>
		/// <returns>The level of the type itself, linked to the levels of its versioned base classes.</returns>
		public static VersionedLevel Build(string typeName, List<VersionedClass> chain, List<VersionedProblem> problems)
		{
			var levelCount = 0;
			foreach (var cls in chain)
			{
				if (cls.Versioned)
					levelCount++;
			}

			// built from the top base class down, so each level can link to its base
			VersionedLevel? level = null;
			var memberCount = 0;
			for (var i = chain.Count - 1; i >= 0; i--)
			{
				var cls = chain[i];
				if (!cls.Versioned)
				{
					// a class that is not versioned has no block, so it can't hold members
					var names = new List<string>();
					foreach (var member in cls.Members)
					{
						if (!member.Excluded && (member.CanWrite || member.Slot >= 1))
							names.Add(member.Name);
					}
					if (names.Count > 0)
						problems.Add(new VersionedProblem(NonVersionedBaseWithMembers(cls.TypeName, names), cls.Source));
					continue;
				}

				var levelProblems = new List<VersionedProblem>();
				var slots = BuildLevel(cls.Members, cls.Reservations, levelProblems, ref memberCount);
				foreach (var problem in levelProblems)
				{
					// slot numbers repeat across classes, so name the class when there is more than one
					problems.Add(new VersionedProblem(
						levelCount > 1 ? $"In '{cls.TypeName}': {problem.Message}" : problem.Message,
						problem.Source ?? cls.Source));
				}

				level = new VersionedLevel(cls.TypeName, slots, level);
			}

			if (memberCount == 0)
				problems.Add(new VersionedProblem($"Type '{typeName}' needs at least one member with [BoisMember(slot)].", null));

			return level ?? new VersionedLevel(typeName, Array.Empty<VersionedSlot>(), null);
		}

		/// <summary>
		/// The slots 1..N of one class.
		/// </summary>
		private static VersionedSlot[] BuildLevel(
			List<VersionedMember> members,
			List<VersionedReservation> reservations,
			List<VersionedProblem> problems,
			ref int memberCount)
		{
			var bySlot = new SortedDictionary<int, VersionedSlot>();

			foreach (var member in members)
			{
				if (member.Excluded)
					continue;

				if (member.Slot < 1)
				{
					// properties with no setter (computed properties) are not data
					if (!member.CanWrite)
						continue;

					problems.Add(new VersionedProblem(
						$"Member '{member.Name}' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
						member.Source));
					continue;
				}

				if (!member.CanWrite)
				{
					problems.Add(new VersionedProblem(
						$"Member '{member.Name}' in slot {member.Slot} can't be written because it has no setter. Add a setter (it can be private or init), or remove [BoisMember].",
						member.Source));
					continue;
				}

				memberCount++;
				if (bySlot.TryGetValue(member.Slot, out var existing))
				{
					problems.Add(new VersionedProblem(
						$"Slot {member.Slot} is used by both {SlotOwner(existing)} and member '{member.Name}'. Each slot can be used once.",
						member.Source));
					continue;
				}
				bySlot.Add(member.Slot, new VersionedSlot(member.Slot, member, null));
			}

			foreach (var reservation in reservations)
			{
				if (reservation.Slot < 1)
				{
					problems.Add(new VersionedProblem(
						$"Reserved slot {reservation.Slot} is invalid. Slots start at 1.",
						reservation.Source));
					continue;
				}

				if (!reservation.TypeIsValid)
				{
					problems.Add(new VersionedProblem(
						reservation.TypeName == null
							? $"Reserved slot {reservation.Slot} needs the removed member's type, e.g. [BoisReserved({reservation.Slot}, typeof(string))]."
							: $"Reserved slot {reservation.Slot} has type '{reservation.TypeName}', which can't be serialized. Use the removed member's exact type, or typeof(BoisSkip.Contract).",
						reservation.Source));
					continue;
				}

				if (bySlot.TryGetValue(reservation.Slot, out var existing))
				{
					problems.Add(new VersionedProblem(
						$"Slot {reservation.Slot} is used by both {SlotOwner(existing)} and a reservation. Each slot can be used once; never reuse a reserved slot.",
						reservation.Source));
					continue;
				}
				bySlot.Add(reservation.Slot, new VersionedSlot(reservation.Slot, null, reservation));
			}

			var highest = 0;
			foreach (var slot in bySlot.Keys)
				highest = slot;

			var slots = new VersionedSlot[highest];
			for (var slot = 1; slot <= highest; slot++)
			{
				if (bySlot.TryGetValue(slot, out var found))
				{
					slots[slot - 1] = found;
					continue;
				}

				problems.Add(new VersionedProblem(
					$"Slot {slot} is missing. If a member was removed, add [BoisReserved({slot}, typeof(<removed member's type>))].",
					null));
			}

			return slots;
		}

		/// <summary>
		/// The slot list as stable text, one line per slot, for snapshot tests and code review. With versioned base
		/// classes, the slots are grouped by class, the top base class first.
		/// </summary>
		public static string Describe(VersionedLevel level)
		{
			var text = new StringBuilder();
			text.Append(level.TypeName).Append(" (versioned)");
			if (level.Base == null)
			{
				AppendSlots(text, level.Slots);
				return text.ToString();
			}

			var levels = new List<VersionedLevel>();
			for (var current = level; current != null; current = current.Base)
				levels.Insert(0, current);

			foreach (var current in levels)
			{
				text.Append('\n').Append(current.TypeName).Append(':');
				AppendSlots(text, current.Slots);
			}
			return text.ToString();
		}

		private static void AppendSlots(StringBuilder text, VersionedSlot[] slots)
		{
			foreach (var slot in slots)
			{
				text.Append('\n').Append(slot.Slot).Append(": ");
				if (slot.Member != null)
					text.Append(slot.Member.Name).Append(' ').Append(slot.Member.TypeName);
				else
					text.Append("reserved ").Append(slot.Reservation!.TypeName);
			}
		}

		private static string SlotOwner(VersionedSlot slot)
			=> slot.Member != null ? $"member '{slot.Member.Name}'" : "a reservation";
	}
}
