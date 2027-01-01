using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Roleplay.Units;

internal record Spot( float X, float Y, float Z );
internal record Drop( Item Item, Spot Position );
internal sealed class InventoryData
{
	public Dictionary<string, Freight> Freight { get; set; } = new();
	public Dictionary<Guid, Bag> Bags { get; set; } = new();
	public Dictionary<Guid, Drop> Ground { get; set; } = new();
	public Bag Read( Guid id ) => Bags.GetValueOrDefault( id ) ?? new();
	public Bag Edit( Guid id, long revision )
	{
		var bag = Read( id );
		if ( bag.Revision != revision ) throw new UnitError( "Stale" );
		Bags[id] = bag;
		bag.Revision++;
		return bag;
	}

	public void DropItem( Bag bag, Item item, Spot point )
	{
		bag.Remove( item );
		Ground.Add( item.Id, new( item with { At = new( Pocket.Ground ), Shortcut = null }, point ) );
	}

	public void Take( Bag bag, Guid id, Func<Spot, bool> near, Place destination = null )
	{
		if ( !Ground.TryGetValue( id, out var drop ) || !near( drop.Position ) ) throw new UnitError( "OutOfRange" );
		bag.Receive( drop.Item, destination );
		Ground.Remove( id );
	}
}

internal sealed class InventoryStore( Func<Actor, string, bool> atDesk, Func<string, InventoryData> decode,
	Func<InventoryData, string> encode, bool samples ) : IInventory, IWorldRegistry
{
	readonly Dictionary<Guid, string> warehouses = new();
	public InventoryData Current { get; private set; } = new();
	public IWorldRegistry World => this;
	public TerminalBinding ResolveTerminal( Guid id ) => warehouses.TryGetValue( id, out var unit )
		? new( id, unit, true, true, false ) : null;
	public bool CanInteract( Actor actor, Guid id ) => warehouses.TryGetValue( id, out var unit ) && atDesk( actor, unit );
	public void Reconcile( string raw ) => Current = Load( raw );
	InventoryData Load( string raw )
	{
		if ( raw == null ) return new();
		InventoryData data;
		try { data = decode( raw ); }
		catch ( UnitError ) { throw; }
		catch { throw new UnitError( "MigrationRequired" ); }
		if ( data == null ) throw new UnitError( "MigrationRequired" );
		Validate( data );
		return data;
	}

	[DoesNotReturn]
	static void Invalid() => throw new UnitError( "MigrationRequired" );

	static void Validate( InventoryData data )
	{
		if ( data.Freight == null || data.Bags == null || data.Ground == null ) Invalid();
		var ids = new HashSet<Guid>();
		foreach ( var (key, freight) in data.Freight )
		{
			if ( string.IsNullOrWhiteSpace( key ) || freight == null || freight.Goods == null || freight.Queue == null ) Invalid();
			foreach ( var item in freight.Goods ) ValidateItem( item, ids );
			foreach ( var order in freight.Queue )
			{
				if ( order == null || order.Id == Guid.Empty || order.Type == null || !Items.Types.ContainsKey( order.Type ) ||
					order.Count < 1 || order.Paid == null || order.Paid.Length != Freight.Materials.Length ||
					order.Paid.Any( paid => paid < 0 ) || order.Seconds < 1 ) Invalid();
			}
		}
		foreach ( var (id, bag) in data.Bags )
		{
			if ( id == Guid.Empty || bag == null || bag.Revision < 0 || bag.List == null ) Invalid();
			foreach ( var item in bag.List ) ValidateItem( item, ids );
			if ( bag.Hand != null ) ValidateItem( bag.Hand, ids );
			ValidateBagLayout( bag );
		}
		foreach ( var (id, drop) in data.Ground )
		{
			if ( id == Guid.Empty || drop?.Item == null || drop.Position == null || drop.Item.Id != id ||
				drop.Item.At?.Area != Pocket.Ground || !float.IsFinite( drop.Position.X ) ||
				!float.IsFinite( drop.Position.Y ) || !float.IsFinite( drop.Position.Z ) ) Invalid();
			ValidateItem( drop.Item, ids );
		}
	}

	static void ValidateItem( Item item, HashSet<Guid> ids )
	{
		if ( item == null || item.Id == Guid.Empty || !ids.Add( item.Id ) ) Invalid();
		ItemDefinition info = null;
		if ( string.IsNullOrWhiteSpace( item.Type ) || !Items.Types.TryGetValue( item.Type, out info ) ) throw new UnitError( "MigrationRequired" );
		if ( item.Count < 1 || !item.Packed && item.Count > info.Limit ) Invalid();
		if ( item.At == null || !Enum.IsDefined( item.At.Area ) ) Invalid();
		if ( item.Shortcut is < 0 or >= Items.QuickSlots || item.Shortcut.HasValue && item.At.Area != Pocket.Grid ) Invalid();
		ValidatePlace( item, info );
		if ( item.Contents == null ) return;
		if ( info.Kind != ItemKind.Backpack ) Invalid();
		foreach ( var child in item.Contents ) ValidateItem( child, ids );
		ValidatePackLayout( item, info );
	}

	static void ValidatePlace( Item item, ItemDefinition info )
	{
		var at = item.At;
		int width = at.Turn ? info.Height : info.Width;
		int height = at.Turn ? info.Width : info.Height;
		switch ( at.Area )
		{
			case Pocket.Grid:
				if ( at.X < 0 || at.Y < 0 || at.X + width > Items.Columns || at.Y + height > Items.Rows ) Invalid();
				break;
			case Pocket.Quick:
				if ( at.Y != 0 || at.Turn || at.X < 0 || at.X >= Items.QuickSlots ||
					info.Kind is ItemKind.Backpack or ItemKind.Clothing or ItemKind.Armor ) Invalid();
				break;
			case Pocket.Wear:
				if ( at.Y != 0 || at.Turn || at.X < 0 || at.X >= Items.EquipmentSlots.Length || info.Slot != at.X ) Invalid();
				break;
			case Pocket.Pack:
				if ( at.X < 0 || at.Y < 0 ) Invalid();
				break;
			case Pocket.Stock:
			case Pocket.Ground:
				break;
			default: Invalid(); break;
		}
	}

	static void Mark( bool[,] used, int x, int y, int width, int height )
	{
		for ( int dy = 0; dy < height; dy++ )
		for ( int dx = 0; dx < width; dx++ )
		{
			if ( used[y + dy, x + dx] ) Invalid();
			used[y + dy, x + dx] = true;
		}
	}

	static void ValidatePackLayout( Item pack, ItemDefinition info )
	{
		var used = new bool[info.Rows, info.Columns];
		foreach ( var child in pack.Contents )
		{
			if ( child.At.Area != Pocket.Pack ) Invalid();
			var childInfo = child.Info();
			if ( childInfo.Kind == ItemKind.Backpack ) Invalid();
			int width = child.At.Turn ? childInfo.Height : childInfo.Width;
			int height = child.At.Turn ? childInfo.Width : childInfo.Height;
			if ( child.At.X + width > info.Columns || child.At.Y + height > info.Rows ) Invalid();
			Mark( used, child.At.X, child.At.Y, width, height );
		}
	}

	static void ValidateBagLayout( Bag bag )
	{
		var grid = new bool[Items.Rows, Items.Columns];
		var wear = new bool[Items.EquipmentSlots.Length];
		var quick = new bool[Items.QuickSlots];
		foreach ( var item in bag.List )
		{
			var info = item.Info();
			if ( item.At.Area == Pocket.Grid )
			{
				int width = item.At.Turn ? info.Height : info.Width;
				int height = item.At.Turn ? info.Width : info.Height;
				Mark( grid, item.At.X, item.At.Y, width, height );
				if ( item.Shortcut is { } slot )
				{
					if ( quick[slot] ) Invalid();
					quick[slot] = true;
				}
			}
			else if ( item.At.Area == Pocket.Wear )
			{
				if ( wear[item.At.X] ) Invalid();
				wear[item.At.X] = true;
			}
			else if ( item.At.Area == Pocket.Quick )
			{
				if ( quick[item.At.X] ) Invalid();
				quick[item.At.X] = true;
			}
			else if ( item.At.Area == Pocket.Pack ) Invalid();
		}
	}

	public void EnsureWarehouse( Participants data, string unit, Guid container )
	{
		warehouses[container] = unit;
		var ledger = Load( data.Inventory );
		bool existing = ledger.Bags.TryGetValue( container, out var stock );
		if ( existing && (!samples || (stock.ArmorStocked && stock.WeaponsIssued)) ) return;
		if ( !existing ) ledger.Bags.Add( container, stock = new Bag() );
		if ( samples && !existing )
		{
			void Add( string type, int count = 1 ) => stock.List.Add( new( Guid.NewGuid(), type, count,
				new( Pocket.Stock ), type == "pack" ? new() : null ) );
			Add( "gas", 125 );
			Add( "gas", 125 );
			Add( "chip", 8 );
			Add( "case" );
			Add( "plate" );
			Add( "plate" );
			Add( "pack" );
		}
		if ( samples )
		{
			if ( !stock.ArmorStocked ) stock.List.AddRange( Items.SampleArmor() );
			if ( !stock.WeaponsIssued )
			{
				foreach ( var gun in Items.Types.Values.Where( i => i.Kind == ItemKind.Weapon ) )
				{
					if ( gun.AmmoKey == null || !Items.Types.ContainsKey( gun.AmmoKey ) ) continue;
					stock.List.Add( new( Guid.NewGuid(), gun.Key, 1, new( Pocket.Stock ) ) );
					stock.List.Add( new( Guid.NewGuid(), gun.AmmoKey, 4, new( Pocket.Stock ) ) );
				}
				stock.WeaponsIssued = true;
			}
			stock.ArmorStocked = true;
			if ( existing ) stock.Revision++;
		}
		data.Inventory = encode( ledger );
	}

	public Cargo MoveItem( Participants data, Actor actor, Command c, Guid warehouse, long maxMass )
	{
		if ( c.Terminal != warehouse || !CanInteract( actor, warehouse ) ) throw new UnitError( "InvalidTerminal" );
		bool deposit = c.Action == Operation.Deposit;
		var src = deposit ? actor.Character : warehouse;
		var dst = deposit ? warehouse : actor.Character;
		var ledger = Load( data.Inventory );
		var from = ledger.Edit( src, c.SourceRevision );
		var to = ledger.Edit( dst, c.DestinationRevision );
		bool hand = c.Value == "hand";
		var item = deposit && hand ? from.Hand : from.Find( c.Target );
		if ( item == null || item.Id != c.Target || hand && !item.Packed ) throw new UnitError( "ItemNotFound" );
		if ( item.Packed )
		{
			if ( c.Delta < 1 || c.Delta > item.Count || !hand && c.Delta != 1 ) throw new UnitError( "InvalidQuantity" );
			var part = item with { Count = (int)c.Delta };
			if ( deposit )
			{
				if ( part.Mass() + to.Mass() > maxMass ) throw new UnitError( "OverCapacity" );
				Freight.Merge( to.List, part.Type, part.Count );
				from.Hand = Freight.Rest( item, part.Count );
			}
			else
			{
				if ( hand ) Freight.Carry( to, part );
				else to.Receive( new( Guid.NewGuid(), item.Type, item.Info().Limit, new( Pocket.Grid ),
					item.Info().Kind == ItemKind.Backpack ? [] : null ) );
				Freight.Remove( from.List, item, part.Count );
			}
			data.Inventory = encode( ledger );
			return new( item.Id, item.Type, part.Mass(), part.Units(), src, dst, default, 0 );
		}
		if ( deposit && item.At.Area == Pocket.Wear ) throw new UnitError( "Equipped" );
		long count = c.Delta == 0 ? item.Count : c.Delta;
		if ( count < 1 || deposit && count > item.Count || item.Info().Limit == 1 && count != 1 ) throw new UnitError( "InvalidQuantity" );
		var remaining = count;
		long mass = 0;
		// Transfer real instances, including the contents of each backpack, in one ledger commit.
		IEnumerable<Item> sources = [item];
		if ( remaining > item.Count )
			sources = sources.Concat( from.List.Where( i => !i.Packed && i.Type == item.Type && i.Id != item.Id ) ).ToArray();
		foreach ( var source in sources )
		{
			var moved = source;
			if ( remaining < source.Count )
			{
				if ( source.Contents != null ) throw new UnitError( "InvalidQuantity" );
				var list = source.At.Area == Pocket.Pack ? from.Pack().Contents : from.List;
				list[list.IndexOf( source )] = source with { Id = Guid.NewGuid(), Count = source.Count - (int)remaining };
				moved = source with { Count = (int)remaining };
			}
			else from.Remove( source );
			mass += moved.Mass();
			if ( deposit )
			{
				if ( mass + to.Mass() > maxMass ) throw new UnitError( "OverCapacity" );
				to.List.Add( moved with { At = new( Pocket.Stock ) } );
			}
			else to.Receive( moved, source.Id == item.Id ? c.Destination : null );
			remaining -= moved.Count;
			if ( remaining == 0 ) break;
		}
		if ( remaining != 0 ) throw new UnitError( "InvalidQuantity" );
		data.Inventory = encode( ledger );
		return new( item.Id, item.Type, mass, count, src, dst, default, 0 );
	}

	// The resource key is the balance identifier. No second mutable material ledger.
	internal IEnumerable<StockLine> Balances( Guid container ) => Current.Read( container ).List
		.GroupBy( i => (i.Type, i.Packed) ).OrderBy( g => g.Key.Type )
		.Select( g => new StockLine( g.Key.Type, g.First().Title(), g.Sum( i => i.Units() ), g.Sum( i => i.Mass() ) ) );

	public Cargo[] Page( Participants data, Actor actor, Guid container, int offset, int limit ) =>
		!CanInteract( actor, container ) ? [] : Current.Read( container ).List.Skip( offset ).Take( limit )
			.Select( i => new Cargo( i.Id, i.Type, i.Mass(), i.Count, container, default, default, 0 ) ).ToArray();

	public Cargo ConsumeCrate( Participants data, Actor actor, Guid item, Guid terminal, long revision ) => throw new UnitError( "MaterialsDisabled" );
	public Cargo CreateCrate( Participants data, Actor actor, Material kind, string package, Guid terminal, long revision ) => throw new UnitError( "MaterialsDisabled" );
	public Cargo AdjustWarehouse( Participants data, Actor actor, Command c, Guid container, long maxMass ) => throw new UnitError( "AdjustmentDisabled" );

	public string Stage( string raw, Guid character, long revision, Action<InventoryData, Bag> change, out InventoryData ledger )
	{
		ledger = Load( raw );
		change( ledger, ledger.Edit( character, revision ) );
		Validate( ledger );
		return encode( ledger );
	}

	internal void Publish( InventoryData ledger ) => Current = ledger;
}

internal record StockLine( string Key, string Name, long Quantity, long Mass );
internal record Movement( DateTime Utc, Guid Character, string Name, long Count, bool Deposit, bool Admin );
internal record StockReport( long Mass, long Capacity, StockLine[] Lines, Movement[] Journal, string[] Allowed, string[] Craft = null, string[] Crates = null );

internal sealed partial class UnitService
{
	internal StockReport Report( Actor actor, int offset, string unit = null )
	{
		lock ( gate )
		{
			if ( blocked || projectionPending || inventory is not InventoryStore store || !access.Current( actor ) ) return null;
			var member = state.Members.GetValueOrDefault( actor.Character );
			unit ??= member?.Unit;
			if ( unit == null || !state.Units.TryGetValue( unit, out var stock ) ) return null;
			if ( unit != member?.Unit && !CanInspect( actor ) ) return null;
			var bag = store.Current.Read( stock.Container );
			var lines = store.Balances( stock.Container ).Skip( offset ).Take( 25 ).ToArray();
			var journal = state.History.AsEnumerable().Reverse().Where( e => e.Scope == unit &&
				e.Command.Action is Operation.Deposit or Operation.Withdraw ).Skip( offset ).Take( 25 )
				.Select( e => new Movement( e.Utc, e.Actor.Character,
					e.Shipment == null ? e.Command.Target.ToString() : Items.Types.GetValueOrDefault( e.Shipment.Definition )?.Name ?? e.Shipment.Definition,
					e.Shipment?.Quantity ?? 0, e.Command.Action == Operation.Deposit, e.Override ) ).ToArray();
			return new( bag.Mass(), definitions[unit].MaxMass, lines, journal,
				member?.Unit == unit && member.Position == Position.Commander ? stock.WarehouseRanks ?? [] : null,
				stock.CraftRanks ?? [], stock.CrateRanks ?? [] );
		}
	}

	internal string ProductionUnit( Actor actor, bool craft = false )
	{
		if ( blocked || projectionPending || !access.Current( actor ) ||
			!state.Members.TryGetValue( actor.Character, out var member ) ) return null;
		return !craft || member.Position == Position.Commander ||
			state.Units[member.Unit].CraftRanks?.Contains( personnel.Rank( state.Data, actor.Character ) ) == true ? member.Unit : null;
	}

	internal bool CanCarry( Actor actor, string unit ) =>
		access is IWarehouseAccess rights && rights.OverrideWarehouse( actor, true ) ||
		state.Members.TryGetValue( actor.Character, out var member ) && member.Unit == unit &&
		(member.Position == Position.Commander || state.Units[unit].CrateRanks?.Contains( personnel.Rank( state.Data, actor.Character ) ) == true);

	internal bool CanInspect( Actor actor ) => access is IWarehouseAccess rights &&
		(rights.OverrideWarehouse( actor, false ) || rights.OverrideWarehouse( actor, true ));

	internal long Capacity( string unit ) => definitions[unit].MaxMass;

	internal bool CanManage( Actor actor, string unit ) =>
		Can( state, actor.Character, unit, "unit.warehouse.withdraw" ) ||
		access is IWarehouseAccess rights && rights.OverrideWarehouse( actor, true );

	internal Result Unload( Actor actor, string unit )
	{
		if ( unit == null || !state.Units.ContainsKey( unit ) || !CanManage( actor, unit ) )
			return new( "PermissionDenied" );
		var desk = Warehouse( actor, unit );
		if ( desk == default || inventory is not InventoryStore store ) return new( "InvalidTerminal" );
		var bag = store.Current.Read( actor.Character );
		if ( bag.Hand is not { Packed: true } box ) return new( "ItemNotFound" );
		return Execute( actor, new( Guid.NewGuid(), Operation.Deposit, box.Id, Value: "hand", Terminal: desk,
			Delta: box.Count, SourceRevision: bag.Revision, DestinationRevision: store.Current.Read( desk ).Revision ) );
	}

	internal Guid Warehouse( Actor actor, string unit = null )
	{
		lock ( gate )
		{
			if ( blocked || projectionPending || !access.Current( actor ) ) return default;
			unit ??= state.Members.GetValueOrDefault( actor.Character )?.Unit;
			if ( unit == null || !state.Units.TryGetValue( unit, out var stock ) ||
				!(CanManage( actor, unit ) || access is IWarehouseAccess rights && rights.OverrideWarehouse( actor, false )) ) return default;
			var id = stock.Container;
			return inventory.World.CanInteract( actor, id ) ? id : default;
		}
	}

	// Personal moves share the unit journal but do not change the personnel audit sequence.
	internal void ChangeBag( Guid character, long revision, Action<InventoryData, Bag> change )
	{
		lock ( gate )
		{
			Require( !blocked && !busy && !projectionPending && inventory is InventoryStore, "DependencyUnavailable" );
			busy = true;
			try
			{
				var stock = (InventoryStore)inventory;
				var raw = stock.Stage( state.Data.Inventory, character, revision, change, out var ledger );
				var previous = state.Data.Inventory;
				state.Data.Inventory = raw;
				try { store.CommitInventory( state ); }
				catch
				{
					state.Data.Inventory = previous;
					blocked = true;
					throw new UnitError( "CommitOutcomeUnknown" );
				}
				// The staged ledger is isolated from Current until the durable commit succeeds.
				stock.Publish( ledger );
				projectionPending = false;
			}
			finally { busy = false; }
		}
	}
}
