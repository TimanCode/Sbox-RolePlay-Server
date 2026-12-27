using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay.Units;

internal record Spot( float X, float Y, float Z );
internal record Drop( Item Item, Spot Position );
internal sealed class InventoryData
{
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
		Ground.Add( item.Id, new( item with { At = new( Pocket.Ground ) }, point ) );
	}

	public void Take( Bag bag, Guid id, Func<Spot, bool> near, Place destination = null )
	{
		if ( !Ground.TryGetValue( id, out var drop ) || !near( drop.Position ) ) throw new UnitError( "OutOfRange" );
		bag.Receive( drop.Item, destination );
		Ground.Remove( id );
	}
}

internal sealed class InventoryStore( Func<Actor, bool> atDesk, Func<string, InventoryData> decode,
	Func<InventoryData, string> encode, bool samples ) : IInventory, IWorldRegistry
{
	readonly Dictionary<Guid, string> warehouses = new();
	public InventoryData Current { get; private set; } = new();
	public IWorldRegistry World => this;
	public TerminalBinding ResolveTerminal( Guid id ) => warehouses.TryGetValue( id, out var unit )
		? new( id, unit, true, true, false ) : null;
	public bool CanInteract( Actor actor, Guid id ) => warehouses.ContainsKey( id ) && atDesk( actor );
	public void Reconcile( string raw ) => Current = Load( raw );
	InventoryData Load( string raw ) => raw == null ? new() : decode( raw ) ?? throw new UnitError( "MigrationRequired" );

	public void EnsureWarehouse( Participants data, string unit, Guid container )
	{
		warehouses[container] = unit;
		var ledger = Load( data.Inventory );
		bool existing = ledger.Bags.TryGetValue( container, out var stock );
		if ( existing && (!samples || stock.ArmorStocked) ) return;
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
			stock.List.AddRange( Items.SampleArmor() );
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
		var item = from.Find( c.Target );
		from.Remove( item );
		if ( deposit )
		{
			if ( item.Mass() + to.Mass() > maxMass ) throw new UnitError( "OverCapacity" );
			to.List.Add( item with { At = new( Pocket.Stock ) } );
		}
		else to.Receive( item, c.Destination );
		data.Inventory = encode( ledger );
		return new( item.Id, item.Type, item.Mass(), item.Count, src, dst, default, 0 );
	}

	public Cargo[] Page( Participants data, Actor actor, Guid container, int offset, int limit ) =>
		!CanInteract( actor, container ) ? [] : Current.Read( container ).List.Skip( offset ).Take( limit )
			.Select( i => new Cargo( i.Id, i.Type, i.Mass(), i.Count, container, default, default, 0 ) ).ToArray();

	public Cargo ConsumeCrate( Participants data, Actor actor, Guid item, Guid terminal, long revision ) => throw new UnitError( "MaterialsDisabled" );
	public Cargo CreateCrate( Participants data, Actor actor, Material kind, string package, Guid terminal, long revision ) => throw new UnitError( "MaterialsDisabled" );
	public Cargo AdjustWarehouse( Participants data, Actor actor, Command c, Guid container, long maxMass ) => throw new UnitError( "AdjustmentDisabled" );

	public string Stage( string raw, Guid character, long revision, Action<InventoryData, Bag> change )
	{
		var ledger = Load( raw );
		change( ledger, ledger.Edit( character, revision ) );
		return encode( ledger );
	}
}

internal sealed partial class UnitService
{
	internal Guid Warehouse( Actor actor )
	{
		lock ( gate )
		{
			if ( blocked || !access.Current( actor ) || !state.Members.TryGetValue( actor.Character, out var member )
				|| !Can( state, actor.Character, member.Unit, "unit.warehouse.view" ) ) return default;
			var id = state.Units[member.Unit].Container;
			return inventory.World.CanInteract( actor, id ) ? id : default;
		}
	}

	// Personal moves share the unit journal but do not change the personnel audit sequence.
	internal void ChangeBag( Guid character, long revision, Action<InventoryData, Bag> change )
	{
		lock ( gate )
		{
			Require( !blocked && !busy && inventory is InventoryStore, "DependencyUnavailable" );
			busy = true;
			try
			{
				var raw = ((InventoryStore)inventory).Stage( state.Data.Inventory, character, revision, change );
				var previous = state.Data.Inventory;
				state.Data.Inventory = raw;
				try { store.Commit( state ); }
				catch
				{
					state.Data.Inventory = previous;
					blocked = true;
					throw new UnitError( "CommitOutcomeUnknown" );
				}
				Reconcile();
			}
			finally { busy = false; }
		}
	}
}
