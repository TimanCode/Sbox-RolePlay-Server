using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay.Units;

internal enum Pocket { Grid, Quick, Wear, Pack, Stock, Ground }
internal enum ItemKind { Ordinary, Ammo, Weapon, Armor, Clothing, Backpack, Medicine, Document }
internal record ItemType( string Name, int Width, int Height, int Grams,
	int Limit = 1, ItemKind Kind = ItemKind.Ordinary, int Slot = -1, int Columns = 0, int Rows = 0, string Garment = null );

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
	public static IReadOnlyDictionary<string, ItemType> Types { get; } = new Dictionary<string, ItemType>()
	{
		["gas"] = new( "Газ тибанна", 1, 2, 2, 250, ItemKind.Ammo ),
		["plate"] = new( "Лист дюрастали", 3, 2, 16000 ),
		["chip"] = new( "Микросхема", 1, 1, 80, 10 ),
		["case"] = new( "Футляр", 4, 1, 1200 ),
		["pack"] = new( "Полевой рюкзак", 2, 3, 1500, 1, ItemKind.Backpack, 5, 8, 4, "phase2_standard_backpack" ),
		["standard_helmet"] = new( "Белый шлем", 2, 2, 1200, 1, ItemKind.Armor, 0, Garment: "standard_helmet" ),
		["standard_chest"] = new( "Белый нагрудник", 3, 3, 4200, 1, ItemKind.Armor, 1, Garment: "standard_chest" ),
		["standard_legs"] = new( "Белые поножи", 2, 3, 3100, 1, ItemKind.Armor, 3, Garment: "standard_legs" ),
		["l501_helmet"] = new( "Шлем 501-го", 2, 2, 1200, 1, ItemKind.Armor, 0, Garment: "l501_helmet" ),
		["l501_chest"] = new( "Нагрудник 501-го", 3, 3, 4200, 1, ItemKind.Armor, 1, Garment: "l501_chest" ),
		["l501_legs"] = new( "Поножи 501-го", 2, 3, 3100, 1, ItemKind.Armor, 3, Garment: "l501_legs" )
	};

	public static IEnumerable<Item> SampleArmor() => Types.Where( pair => pair.Value.Kind == ItemKind.Armor )
		.Select( pair => new Item( Guid.NewGuid(), pair.Key, 1, new( Pocket.Stock ) ) );
}

internal record Place( Pocket Area, int X = 0, int Y = 0, bool Turn = false );
internal record Item( Guid Id, string Type, int Count, Place At, List<Item> Contents = null )
{
	public ItemType Info() => Items.Types[Type];
	public string Preview() => $"ui/gear/{Info().Garment ?? Type}.png";
	public long Mass() => (long)Info().Grams * Count + (Contents?.Sum( i => i.Mass() ) ?? 0);
	public int Width() => At.Turn ? Info().Height : Info().Width;
	public int Height() => At.Turn ? Info().Width : Info().Height;
	public bool Covers( Place p ) => At.Area == p.Area && (p.Area is Pocket.Quick or Pocket.Wear
		? At.X == p.X : p.X >= At.X && p.Y >= At.Y && p.X < At.X + Width() && p.Y < At.Y + Height());
}

internal sealed class Bag
{
	public long Revision { get; set; }
	public bool ArmorStocked { get; set; }
	public string WornGarments() => string.Join( "|", List.Where( i => i.At.Area == Pocket.Wear )
		.OrderBy( i => i.At.X ).Select( i => i.Info().Garment ).Where( name => name != null ) );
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

	public void Unequip( Guid id )
	{
		var item = Find( id );
		if ( item.At.Area != Pocket.Wear ) throw new UnitError( "InvalidTarget" );
		// Find space before removing the original so a full bag leaves it equipped.
		Receive( item );
		Remove( item );
	}

	public void Receive( Item item, Place destination = null )
	{
		if ( destination != null )
		{
			if ( !Fits( item, destination, false ) ) throw new UnitError( "NoSpace" );
			Insert( item, destination );
			return;
		}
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
