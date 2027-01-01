using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay.Units;

internal enum Pocket { Grid, Quick, Wear, Pack, Stock, Ground }

internal static class Items
{
	public const int Columns = 8, Rows = 16, GroundRows = 10, QuickSlots = 5, Capacity = 30000, PackCapacity = 15000;
	public static readonly (string Name, string Icon)[] EquipmentSlots =
	[
		("Шлем", "ui/gear/helmet.png"),
		("Верх", "ui/gear/chest.png"),
		("Пояс", "ui/gear/belt.png"),
		("Низ", "ui/gear/legs.png"),
		("Аксессуар", "ui/gear/visor.png"),
		("Рюкзак", "ui/gear/pack.png"),
		("Другое", "ui/gear/datapad.png"),
		("Визор", "ui/gear/visor.png"),
		("Дальномер", "gps_fixed"),
		("Антенна", "settings_input_antenna"),
		("Наплечник", "shield"),
		("Разгрузка", "view_column"),
		("Кама", "checkroom"),
		("Кобура", "work_outline")
	];
#if SANDBOX
	[Sandbox.SkipHotload]
#endif
	static IReadOnlyDictionary<string, ItemDefinition> types;
	internal static void Invalidate() => types = null;
	public static IReadOnlyDictionary<string, ItemDefinition> Types => types ??= LoadTypes();

	static Dictionary<string, ItemDefinition> LoadTypes()
	{
		var result = new Dictionary<string, ItemDefinition>();
		foreach ( var item in ItemDefinition.LoadCatalog() )
		{
			if ( string.IsNullOrWhiteSpace( item.Key ) || item.Width < 1 || item.Height < 1 || item.Grams < 0 ||
				item.Limit < 1 || (item.Kind == ItemKind.Backpack && (item.Columns < 1 || item.Rows < 1)) )
				throw new InvalidOperationException( $"Invalid inventory item '{item.Key}'" );
			result.Add( item.Key, item );
		}
		return result;
	}

	public static IEnumerable<Item> SampleArmor() => Types.Where( pair => pair.Value.Kind == ItemKind.Armor )
		.Select( pair => new Item( Guid.NewGuid(), pair.Key, 1, new( Pocket.Stock ) ) );
}

internal record Place( Pocket Area, int X = 0, int Y = 0, bool Turn = false );
internal record Item( Guid Id, string Type, int Count, Place At, List<Item> Contents = null, bool Packed = false )
{
	// Normalize saved model-specific cells, including stacks inside backpacks.
	public string Type { get; init; } = Type switch
	{
		"dc15a_cell" or "dc17m_cell" or "westar_m5_cell" => "dc15s_cell",
		"dual_dc17_cell" => "dc17_cell",
		_ => Type
	};

	public int? Shortcut { get; init; }
	public int? QuickSlot() => At.Area == Pocket.Quick ? At.X : At.Area == Pocket.Grid ? Shortcut : null;
	public ItemDefinition Info() => Items.Types[Type];
	public string Preview() => Info().IconPath;
	public string Title() => Packed ? $"Ящик / {Info().Name}" : Info().Name;
	public long Units() => (long)Count * (Packed ? Info().Limit : 1);
	public long ContentsMass() => Contents?.Sum( i => i.Mass() ) ?? 0;
	public long Mass() => Info().Grams * Units() + ContentsMass();
	public int Width() => At.Turn ? Info().Height : Info().Width;
	public int Height() => At.Turn ? Info().Width : Info().Height;
	public bool Covers( Place p ) => p.Area == Pocket.Quick ? QuickSlot() == p.X : At.Area == p.Area && (p.Area == Pocket.Wear
		? At.X == p.X : p.X >= At.X && p.Y >= At.Y && p.X < At.X + Width() && p.Y < At.Y + Height());
}

internal sealed class Bag
{
	public long Revision { get; set; }
	public Item Hand { get; set; }
	public bool WeaponsIssued { get; set; }
	public bool ArmorStocked { get; set; }
	public string WornGarments() => string.Join( "|", List.Where( i => i.At.Area == Pocket.Wear )
		.OrderBy( i => i.At.X ).Select( i => i.Info().Garment ).Where( name => name != null ) );
	public List<Item> List { get; set; } = new();
	public long Mass() => List.Sum( i => i.At.Area == Pocket.Wear ? 0L : i.Mass() );
	public long PackMass() => Pack()?.ContentsMass() ?? 0;
	public Item Pack() => List.FirstOrDefault( i => i.At.Area == Pocket.Wear && i.Info().Kind == ItemKind.Backpack );
	public IEnumerable<Item> Visible() => List.Concat( Pack()?.Contents ?? [] );
	public Item Find( Guid id ) => Visible().FirstOrDefault( i => i.Id == id ) ?? throw new UnitError( "ItemNotFound" );
	public void Remove( Item item )
	{
		if ( !List.Remove( item ) && Pack()?.Contents?.Remove( item ) != true ) throw new UnitError( "ItemNotFound" );
	}

	public bool FitsPackWeight( Item item, int amount )
	{
		var pack = Pack();
		if ( pack == null ) return false;
		if ( pack.Contents.Any( i => i.Id == item.Id ) ) return true;
		return pack.ContentsMass() + (item with { Count = amount }).Mass() <= Items.PackCapacity;
	}

	public bool Fits( Item item, Place p, bool moving )
	{
		var info = item.Info();
		if ( p.X < 0 || p.Y < 0 ) return false;
		bool Other( Item i ) => !moving || item.Id != i.Id;
		if ( p.Area == Pocket.Quick )
			return p.Y == 0 && !p.Turn && p.X < Items.QuickSlots &&
				info.Kind is not (ItemKind.Backpack or ItemKind.Clothing or ItemKind.Armor) &&
				!List.Any( i => Other( i ) && i.Covers( p ) ) &&
				(moving && item.At.Area == Pocket.Grid || FreeGrid( item ) != null);
		if ( p.Area == Pocket.Wear )
			return p.Y == 0 && !p.Turn && info.Slot == p.X && p.X < Items.EquipmentSlots.Length &&
				!List.Any( i => Other( i ) && i.Covers( p ) );
		if ( p.Area is not (Pocket.Grid or Pocket.Pack) ) return false;
		var pack = Pack();
		if ( p.Area == Pocket.Pack && (info.Kind == ItemKind.Backpack || !FitsPackWeight( item, item.Count )) ) return false;
		int w = p.Turn ? info.Height : info.Width, h = p.Turn ? info.Width : info.Height;
		if ( p.X > (p.Area == Pocket.Grid ? Items.Columns : pack.Info().Columns) - w ||
			p.Y > (p.Area == Pocket.Grid ? Items.Rows : pack.Info().Rows) - h ) return false;
		return !Visible().Any( i => Other( i ) && i.At.Area == p.Area && i.At.X < p.X + w && i.At.Y < p.Y + h
			&& p.X < i.At.X + i.Width() && p.Y < i.At.Y + i.Height() );
	}

	Place FreeGrid( Item item )
	{
		for ( int t = 0; t < 2; t++ )
		for ( int y = 0; y < Items.Rows; y++ )
		for ( int x = 0; x < Items.Columns; x++ )
		{
			var cell = new Place( Pocket.Grid, x, y, t == 1 );
			if ( Fits( item, cell, false ) ) return cell;
		}
		return null;
	}

	public void RestoreShortcuts()
	{
		foreach ( var item in List.Where( i => i.At.Area == Pocket.Quick ).ToArray() )
		{
			if ( FreeGrid( item ) is not { } cell ) continue;
			var clothing = item.Info().Kind is ItemKind.Armor or ItemKind.Clothing or ItemKind.Backpack;
			List[List.IndexOf( item )] = item with { At = cell, Shortcut = clothing ? null : item.At.X };
		}
	}

	void Insert( Item item, Place p )
	{
		if ( p.Area == Pocket.Quick )
		{
			item = item with { Shortcut = p.X };
			p = FreeGrid( item ) ?? throw new UnitError( "NoSpace" );
		}
		if ( p.Area != Pocket.Grid ) item = item with { Shortcut = null };
		var list = p.Area == Pocket.Pack ? Pack().Contents : List;
		list.Add( item with { At = p } );
	}

	// Preview and commit use the same layout, including the space freed by the incoming item.
	public Bag Replacement( Item item, Place p, int amount )
	{
		if ( p.Area is not (Pocket.Wear or Pocket.Quick) || item.At.Area is not (Pocket.Grid or Pocket.Pack) )
			return null;
		var old = List.FirstOrDefault( i => i.Id != item.Id && i.Covers( p ) );
		if ( old == null || old.At.Area == Pocket.Quick ) return null;
		var next = new Bag { List = List.ToList() };
		if ( Pack() is { } pack && pack.Id != old.Id )
			next.List[List.IndexOf( pack )] = pack with { Contents = new( pack.Contents ) };
		if ( p.Area == Pocket.Quick )
			next.List[List.IndexOf( old )] = old with { Shortcut = null };
		else
			next.Remove( old );
		try
		{
			next.Move( item.Id, p, amount );
			if ( p.Area == Pocket.Quick )
				next.List[List.IndexOf( old )] = old with { Shortcut = item.Shortcut };
			else if ( next.Fits( old, item.At, false ) )
				next.Insert( old, item.At );
			else
				next.Receive( old );
			return next;
		}
		catch ( UnitError ) { return null; }
	}

	public void Move( Guid id, Place p, int amount )
	{
		var item = Find( id );
		if ( amount < 1 || amount > item.Count ) throw new UnitError( "InvalidQuantity" );
		var target = Visible().FirstOrDefault( i => i.Id != id && i.Covers( p ) );
		if ( target != null && p.Area is Pocket.Wear or Pocket.Quick )
		{
			List = Replacement( item, p, amount )?.List ?? throw new UnitError( "NoSpace" );
			return;
		}
		if ( p.Area == Pocket.Quick && item.At.Area == Pocket.Grid )
		{
			if ( !Fits( item, p, true ) ) throw new UnitError( "NoSpace" );
			List[List.IndexOf( item )] = item with { Shortcut = item.Shortcut == p.X ? null : p.X };
			return;
		}
		if ( target != null && target.Type == item.Type && target.Count < item.Info().Limit )
		{
			amount = Math.Min( amount, item.Info().Limit - target.Count );
			if ( p.Area == Pocket.Pack && !FitsPackWeight( item, amount ) ) throw new UnitError( "NoSpace" );
			Remove( target );
			Insert( target with { Count = target.Count + amount }, target.At );
		}
		else
		{
			if ( !Fits( item with { Count = amount }, p, amount == item.Count ) ) throw new UnitError( "NoSpace" );
			Insert( item with { Id = amount == item.Count ? id : Guid.NewGuid(), Count = amount, Shortcut = amount == item.Count ? item.Shortcut : null }, p );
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
		item = item with { Shortcut = null };
		if ( item.Packed ) throw new UnitError( "InvalidTarget" );
		if ( destination != null )
		{
			if ( !Fits( item, destination, false ) ) throw new UnitError( "NoSpace" );
			Insert( item, destination );
			return;
		}
		if ( FreeGrid( item ) is { } cell )
		{
			Insert( item, cell );
			return;
		}
		if ( Pack() is { } pack )
		{
			for ( int t = 0; t < 2; t++ )
			for ( int y = 0; y < pack.Info().Rows; y++ )
			for ( int x = 0; x < pack.Info().Columns; x++ )
			{
				var p = new Place( Pocket.Pack, x, y, t == 1 );
				if ( !Fits( item, p, false ) ) continue;
				Insert( item, p );
				return;
			}
		}
		throw new UnitError( "NoSpace" );
	}
}
