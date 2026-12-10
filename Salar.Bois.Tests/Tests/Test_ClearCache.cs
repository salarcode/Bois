using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Salar.Bois.NetFx.Tests.Tests;

[CollectionDefinition("ClearCache", DisableParallelization = true)]
public class ClearCacheTestGroup;

/// <summary>
/// The type caches are static and shared by every test, so these tests must not run in parallel with others.
/// </summary>
[Collection("ClearCache")]
public class Test_ClearCache
{
	public enum ClearCacheKind
	{
		None,
		First,
		Second
	}

	public class ClearCachePlainChild
	{
		public string? Name { get; set; }
		public int Value { get; set; }
	}

	public class ClearCachePlain
	{
		public int Id { get; set; }
		public string? Title { get; set; }
		public ClearCacheKind Kind { get; set; }
		public ClearCacheKind? NullableKind { get; set; }
		public ClearCachePlainChild? Child { get; set; }
		public List<ClearCachePlainChild>? Children { get; set; }
	}

	[BoisContract(Versioned = true)]
	public class ClearCacheVersioned
	{
		[BoisMember(1)]
		public int Id { get; set; }
		[BoisMember(2)]
		public string? Name { get; set; }
		[BoisMember(3)]
		public ClearCacheKind Kind { get; set; }
		[BoisMember(4)]
		public ClearCachePlainChild? Child { get; set; }
	}

	public class ClearCacheGeneric<T>
	{
		public T? Value { get; set; }
		public List<T>? Items { get; set; }
	}

	private static ClearCachePlain CreatePlain() => new()
	{
		Id = 42,
		Title = "plain",
		Kind = ClearCacheKind.Second,
		NullableKind = ClearCacheKind.First,
		Child = new ClearCachePlainChild { Name = "child", Value = 7 },
		Children = [new ClearCachePlainChild { Name = "a", Value = 1 }, new ClearCachePlainChild { Name = "b", Value = 2 }]
	};

	private static ClearCacheVersioned CreateVersioned() => new()
	{
		Id = 9,
		Name = "versioned",
		Kind = ClearCacheKind.First,
		Child = new ClearCachePlainChild { Name = "inner", Value = 3 }
	};

	private static ClearCacheGeneric<ClearCachePlainChild> CreateGeneric() => new()
	{
		Value = new ClearCachePlainChild { Name = "value", Value = 5 },
		Items = [new ClearCachePlainChild { Name = "item", Value = 6 }]
	};

	private static byte[] Write<T>(T value)
	{
		using var memory = new MemoryStream();
		new BoisSerializer().Serialize(value, memory);
		return memory.ToArray();
	}

	private static T Read<T>(byte[] data)
	{
		using var memory = new MemoryStream(data);
		return new BoisSerializer().Deserialize<T>(memory);
	}

	private static void AssertChild(ClearCachePlainChild? expected, ClearCachePlainChild? actual)
	{
		Assert.NotNull(expected);
		Assert.NotNull(actual);
		Assert.Equal(expected.Name, actual.Name);
		Assert.Equal(expected.Value, actual.Value);
	}

	private static void AssertPlain(ClearCachePlain expected, ClearCachePlain actual)
	{
		Assert.Equal(expected.Id, actual.Id);
		Assert.Equal(expected.Title, actual.Title);
		Assert.Equal(expected.Kind, actual.Kind);
		Assert.Equal(expected.NullableKind, actual.NullableKind);
		AssertChild(expected.Child, actual.Child);
		Assert.NotNull(actual.Children);
		Assert.Equal(expected.Children!.Count, actual.Children.Count);
		for (var i = 0; i < expected.Children.Count; i++)
			AssertChild(expected.Children[i], actual.Children[i]);
	}

	private static void AssertVersioned(ClearCacheVersioned expected, ClearCacheVersioned actual)
	{
		Assert.Equal(expected.Id, actual.Id);
		Assert.Equal(expected.Name, actual.Name);
		Assert.Equal(expected.Kind, actual.Kind);
		AssertChild(expected.Child, actual.Child);
	}

	private static void AssertGeneric(ClearCacheGeneric<ClearCachePlainChild> expected, ClearCacheGeneric<ClearCachePlainChild> actual)
	{
		AssertChild(expected.Value, actual.Value);
		Assert.NotNull(actual.Items);
		Assert.Equal(expected.Items!.Count, actual.Items.Count);
		for (var i = 0; i < expected.Items.Count; i++)
			AssertChild(expected.Items[i], actual.Items[i]);
	}

	private static void AssertRoundTrip(byte[] plainBefore, byte[] versionedBefore, byte[] genericBefore)
	{
		var plain = CreatePlain();
		var plainBytes = Write(plain);
		Assert.Equal(plainBefore, plainBytes);
		AssertPlain(plain, Read<ClearCachePlain>(plainBytes));

		var versioned = CreateVersioned();
		var versionedBytes = Write(versioned);
		Assert.Equal(versionedBefore, versionedBytes);
		AssertVersioned(versioned, Read<ClearCacheVersioned>(versionedBytes));

		var generic = CreateGeneric();
		var genericBytes = Write(generic);
		Assert.Equal(genericBefore, genericBytes);
		AssertGeneric(generic, Read<ClearCacheGeneric<ClearCachePlainChild>>(genericBytes));
	}

	[Fact]
	public void ClearCacheThenSerializeAgain()
	{
		var plainBefore = Write(CreatePlain());
		var versionedBefore = Write(CreateVersioned());
		var genericBefore = Write(CreateGeneric());
		AssertRoundTrip(plainBefore, versionedBefore, genericBefore);

		BoisSerializer.ClearCache();
		AssertRoundTrip(plainBefore, versionedBefore, genericBefore);

		BoisSerializer.ClearCache();
		BoisSerializer.ClearCache();
		AssertRoundTrip(plainBefore, versionedBefore, genericBefore);
	}
}
