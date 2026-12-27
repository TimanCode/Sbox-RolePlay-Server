using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay.Units;

internal enum Pocket { Grid, Quick, Wear, Pack, Stock, Ground }
internal enum ItemKind { Ordinary, Ammo, Weapon, Armor, Clothing, Backpack, Medicine, Document }
internal record ItemType( string Name, string Icon, int Width, int Height, int Grams,
	int Limit = 1, ItemKind Kind = ItemKind.Ordinary, int Slot = -1, int Columns = 0, int Rows = 0 );

internal static class Items
{
	public const int Columns = 8, Rows = 14, GroundRows = 10, QuickSlots = 5, Capacity = 30000;
	public static readonly (string Name, string Icon)[] EquipmentSlots =
	[
		("Шлем", "ui/gear/helmet.png"),
		("Верх", "ui/gear/chest.png"),
		("Пояс", "ui/gear/belt.png"),
		("Низ", "ui/gear/legs.png"),
		("Аксессуар", "ui/gear/visor.png"),
		("Рюкзак", "ui/gear/pack.png"),
		("Другое", "ui/gear/datapad.png")
	];
	public static readonly Dictionary<string, ItemType> Types = new()
	{
		["gas"] = new( "Газ тибанна", "propane_tank", 1, 2, 2, 250, ItemKind.Ammo ),
		["plate"] = new( "Лист дюрастали", "layers", 3, 2, 16000 ),
		["chip"] = new( "Микросхема", "memory", 1, 1, 80, 10 ),
		["case"] = new( "Футляр", "inventory_2", 4, 1, 1200 ),
		["pack"] = new( "Полевой рюкзак", "backpack", 2, 3, 1500, 1, ItemKind.Backpack, 5, 8, 4 )
	};
}

internal record Place( Pocket Area, int X = 0, int Y = 0, bool Turn = false );
internal record Item( Guid Id, string Type, int Count, Place At, List<Item> Contents = null )
{
	public ItemType Info() => Items.Types[Type];
	public long Mass() => (long)Info().Grams * Count + (Contents?.Sum( i => i.Mass() ) ?? 0);
	public int Width() => At.Turn ? Info().Height : Info().Width;
	public int Height() => At.Turn ? Info().Width : Info().Height;
	public bool Covers( Place p ) => At.Area == p.Area && (p.Area is Pocket.Quick or Pocket.Wear
		? At.X == p.X : p.X >= At.X && p.Y >= At.Y && p.X < At.X + Width() && p.Y < At.Y + Height());
}

internal sealed class Bag
{
	public long Revision { get; set; }
	public List<Item> List { get; set; } = new();
	public long Mass() => List.Sum( i => i.Mass() );
	public Item Pack() => List.FirstOrDefault( i => i.At.Area == Pocket.Wear && i.Info().Kind == ItemKind.Backpack );
	public IEnumerable<Item> Visible() => List.Concat( Pack()?.Contents ?? [] );
	public Item Find( Guid id ) => Visible().FirstOrDefault( i => i.Id == id ) ?? throw new UnitError( "ItemNotFound" );
	public void Remove( Item item )
	{
		if ( !List.Remove( item ) && Pack()?.Contents?.Remove( item ) != true ) throw new UnitError( "ItemNotFound" );
	}

	public bool Fits( Item item, Place p, bool moving )
	{
		var info = item.Info();
		if ( p.X < 0 || p.Y < 0 ) return false;
		bool Other( Item i ) => !moving || item.Id != i.Id;
		if ( p.Area is Pocket.Wear or Pocket.Quick )
			return p.Y == 0 && !p.Turn && (p.Area == Pocket.Wear ? info.Slot == p.X && p.X < Items.EquipmentSlots.Length
				: p.X < Items.QuickSlots && info.Kind != ItemKind.Backpack) && !List.Any( i => Other( i ) && i.Covers( p ) );
		if ( p.Area is not (Pocket.Grid or Pocket.Pack) ) return false;
		var pack = Pack();
		if ( p.Area == Pocket.Pack && (pack == null || info.Kind == ItemKind.Backpack) ) return false;
		int w = p.Turn ? info.Height : info.Width, h = p.Turn ? info.Width : info.Height;
		if ( p.X > (p.Area == Pocket.Grid ? Items.Columns : pack.Info().Columns) - w ||
			p.Y > (p.Area == Pocket.Grid ? Items.Rows : pack.Info().Rows) - h ) return false;
		return !Visible().Any( i => Other( i ) && i.At.Area == p.Area && i.At.X < p.X + w && i.At.Y < p.Y + h
			&& p.X < i.At.X + i.Width() && p.Y < i.At.Y + i.Height() );
	}

	void Insert( Item item, Place p )
	{
		var list = p.Area == Pocket.Pack ? Pack().Contents : List;
		list.Add( item with { At = p } );
	}

	public void Move( Guid id, Place p, int amount )
	{
		var item = Find( id );
		if ( amount < 1 || amount > item.Count ) throw new UnitError( "InvalidQuantity" );
		var target = Visible().FirstOrDefault( i => i.Id != id && i.Covers( p ) );
		if ( target != null && target.Type == item.Type && target.Count < item.Info().Limit )
		{
			amount = Math.Min( amount, item.Info().Limit - target.Count );
			Remove( target );
			Insert( target with { Count = target.Count + amount }, target.At );
		}
		else
		{
			if ( !Fits( item, p, amount == item.Count ) ) throw new UnitError( "NoSpace" );
			Insert( item with { Id = amount == item.Count ? id : Guid.NewGuid(), Count = amount }, p );
		}
		Remove( item );
		if ( amount < item.Count ) Insert( item with { Count = item.Count - amount }, item.At );
	}

	public void Receive( Item item )
	{
		foreach ( var area in new[] { Pocket.Grid, Pocket.Pack } )
		{
			if ( area == Pocket.Pack && Pack() == null ) continue;
			for ( int t = 0; t < 2; t++ )
			for ( int y = 0; y < (area == Pocket.Grid ? Items.Rows : Pack().Info().Rows); y++ )
			for ( int x = 0; x < (area == Pocket.Grid ? Items.Columns : Pack().Info().Columns); x++ )
			{
				var p = new Place( area, x, y, t == 1 );
				if ( !Fits( item, p, false ) ) continue;
				Insert( item, p );
				return;
			}
		}
		throw new UnitError( "NoSpace" );
	}
}
