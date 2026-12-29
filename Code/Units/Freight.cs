using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay.Units;

public enum StationKind { Supply, Armor, Arms, Medicine, Workshop, Loader }

internal record Order( Guid Id, string Type, int Count, int[] Paid, int Seconds, DateTime Until );

internal sealed class Freight
{
	public static readonly string[] Materials = ["technical", "weapons", "medical"];
	public List<Item> Goods { get; set; } = [];
	public List<Order> Queue { get; set; } = [];

	public static Item Rest( Item item, int count ) => count == item.Count ? null : item with { Count = item.Count - count };

	public static void Remove( List<Item> list, Item item, int count )
	{
		if ( count < 1 || count > item.Count || !list.Remove( item ) ) throw new UnitError( "InvalidQuantity" );
		if ( Rest( item, count ) is { } rest ) list.Add( rest );
	}

	public static void Carry( Bag bag, Item box )
	{
		if ( bag.Hand != null || !box.Packed ) throw new UnitError( "HandsFull" );
		bag.Hand = box with { Id = Guid.NewGuid() };
	}

	public static void Merge( List<Item> list, string key, int count )
	{
		var old = list.FirstOrDefault( i => i.Packed && i.Type == key );
		if ( count < 1 || count > int.MaxValue - (old?.Count ?? 0) ) throw new UnitError( "InvalidQuantity" );
		if ( old == null ) list.Add( new( Guid.NewGuid(), key, count, new( Pocket.Stock ), Packed: true ) );
		else list[list.IndexOf( old )] = old with { Count = old.Count + count };
	}

	public void Add( string key, int count )
	{
		var limit = Items.Types[key].Limit;
		foreach ( var i in Goods.Where( i => i.Type == key && !i.Packed && i.Count < limit ).ToArray() )
		{
			var n = Math.Min( count, limit - i.Count );
			Goods[Goods.IndexOf( i )] = i with { Count = i.Count + n };
			count -= n;
		}
		while ( count > 0 )
		{
			int n = Math.Min( limit, count );
			Goods.Add( new( Guid.NewGuid(), key, n, new( Pocket.Stock ) ) );
			count -= n;
		}
	}

	public static int Total( IEnumerable<Item> items, string key ) =>
		items.Where( i => !i.Packed && i.Type == key ).Sum( i => i.Count );

	static int Spend( List<Item> items, string key, int count )
	{
		foreach ( var i in items.Where( i => !i.Packed && i.Type == key ).ToArray() )
		{
			if ( count == 0 ) break;
			int n = Math.Min( i.Count, count );
			Remove( items, i, n );
			count -= n;
		}
		return count;
	}

	public void Start( string key, int[] costs, int count, int seconds, Bag bag, Freight truck, DateTime now )
	{
		if ( count < 1 || seconds < 1 || Queue.Count >= 32 || costs.Length != Materials.Length ||
			!costs.Any( x => x > 0 ) || costs.Any( x => x < 0 || x > int.MaxValue / count ) )
			throw new UnitError( "InvalidQuantity" );
		var paid = costs.Select( x => x * count ).ToArray();
		for ( int i = 0; i < paid.Length; i++ )
		{
			var k = Materials[i];
			int left = Spend( Goods, k, paid[i] );
			if ( truck != null ) left = Spend( truck.Goods, k, left );
			left = Spend( bag.List, k, left );
			if ( bag.Pack() != null ) left = Spend( bag.Pack().Contents, k, left );
			if ( left != 0 ) throw new UnitError( "InsufficientMaterials" );
		}
		Queue.Add( new( Guid.NewGuid(), key, count, paid, seconds, (Queue.LastOrDefault()?.Until ?? now).AddSeconds( seconds ) ) );
	}

	public void Finish( DateTime now )
	{
		while ( Queue.Count > 0 && Queue[0].Until <= now )
		{
			Merge( Goods, Queue[0].Type, Queue[0].Count );
			Queue.RemoveAt( 0 );
		}
	}

	public void Cancel( Guid id, DateTime now )
	{
		int index = Queue.FindIndex( j => j.Id == id );
		if ( index < 0 || Queue[index].Until <= now ) throw new UnitError( "Stale" );
		var job = Queue[index];
		for ( int i = 0; i < Materials.Length; i++ ) Add( Materials[i], job.Paid[i] );
		Queue.RemoveAt( index );
		for ( int i = index; i < Queue.Count; i++ )
			Queue[i] = Queue[i] with { Until = (i == 0 ? now : Queue[i-1].Until).AddSeconds( Queue[i].Seconds ) };
	}
}
