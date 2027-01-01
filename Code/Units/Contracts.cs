using System;
using System.Collections.Generic;
using Roleplay.Administration;

namespace Roleplay.Units;

internal enum Material { Technical, Weapons, Medical }
internal enum Position { None, Commander, Deputy }
internal enum Operation
{
	Invite, Accept, Decline, CancelInvite, Deputy, RemoveDeputy, Promote, Demote, Kick,
	Discharge, Transfer, Approve, Reject, Cancel,
	Deposit, Withdraw, Credit, Extract,
	AssignCommander, RemoveCommander, Enroll, Expel, SetRank, Adjust, AdjustWarehouse, WarehouseAccess
}

internal record Definition( string Id, string Name, long MaxMass, int Deputies, string[] Ranks, string Policy );
internal record Actor( CommandContext Account, Guid Character );
internal record Command( Guid Request, Operation Action, Guid Target = default, string Unit = null,
	string Value = null, string Reason = null, Guid Terminal = default, Material Kind = default,
	long Delta = 0, long SourceRevision = 0, long DestinationRevision = 0, Place Destination = null );
internal record Result( string Code, Guid Id = default );
internal record Member( string Unit, DateTime Joined, Position Position = Position.None );
internal record Invitation( Guid Id, Actor From, Actor To, string Unit );
internal record Petition( Guid Id, Guid Character, string Source, string Destination, string Reason,
	DateTime Created, Guid From = default, Guid To = default, bool Consent = false, string Status = "Pending",
	string RequestedRank = null, string OriginalRank = null );
internal record UnitData( Guid Container, long Technical = 0, long Weapons = 0, long Medical = 0, string[] WarehouseRanks = null, string[] CraftRanks = null, string[] CrateRanks = null )
{
	public long Balance( Material kind ) => kind switch
	{
		Material.Technical => Technical, Material.Weapons => Weapons, Material.Medical => Medical,
		_ => throw new ArgumentException()
	};
	public UnitData Change( Material kind, long delta )
	{
		var current = Balance( kind );
		if ( delta > 0 && current > long.MaxValue - delta ) throw new UnitError( "Overflow" );
		var amount = checked(current + delta);
		if ( amount < 0 ) throw new UnitError( "InsufficientMaterials" );
		return kind switch
		{
			Material.Technical => this with { Technical = amount },
			Material.Weapons => this with { Weapons = amount },
			_ => this with { Medical = amount }
		};
	}
}
internal record Audit( long Revision, Guid Commit, DateTime Utc, Actor Actor, Command Command,
	string Scope, Guid Subject, string Before, string After, Result Result, string Destination, Cargo Shipment = null, bool Override = false );
internal sealed class Snapshot
{
	public int Schema { get; set; }
	public long Revision { get; set; }
	public Dictionary<string, UnitData> Units { get; set; } = new();
	public Dictionary<Guid, Member> Members { get; set; } = new();
	public Dictionary<Guid, Petition> Requests { get; set; } = new();
	public List<Audit> History { get; set; } = new();
	public Participants Data { get; set; } = new();
}

// Only these staged payloads may be changed by participants. No independent Save or spawn.
internal sealed class Participants
{
	public string Personnel { get; set; }
	public Dictionary<Guid,string> Grades { get; set; } = new();
	public string Inventory { get; set; }
}
internal interface IPersonnel
{
	string BaseUnit { get; }
	bool Officer( string rank );
	int? Order( string rank );
	string Rank( Participants data, Guid character );
	string EntryRank( Participants data, Guid character, Definition unit );
	void SetRank( Participants data, Guid character, string rank );
}
internal interface IWarehouseAccess
{
	bool OverrideWarehouse( Actor actor, bool manage );
}

internal interface IAccess
{
	Actor Online( Guid character );
	bool Current( Actor actor );
	bool KnownPolicy( string policy );
	bool Evaluate( Guid character, string rank, Position position, Definition unit, string permission );
	bool Administrative( Actor actor, string permission, Command command );
	bool Admit( Actor actor, Command command );
	void Denied( Actor actor, Command command, string code );
	bool Archived( Guid character ) => false;
}
internal record Cargo( Guid Item, string Definition, long Mass, long Quantity, Guid Source, Guid Destination,
	Material Kind, long Amount );
internal record TerminalBinding( Guid WorldId, string Unit, bool Enabled, bool Warehouse, bool Materials );
internal interface IWorldRegistry
{
	TerminalBinding ResolveTerminal( Guid worldId );
	bool CanInteract( Actor actor, Guid worldId );
}
internal interface IInventory
{
	// Validate endpoint, range, category, ownership, both revisions and total mass inside the operation.
	IWorldRegistry World { get; }
	Cargo MoveItem( Participants data, Actor actor, Command command, Guid warehouse, long maxMass );
	Cargo ConsumeCrate( Participants data, Actor actor, Guid item, Guid terminal, long revision );
	Cargo CreateCrate( Participants data, Actor actor, Material kind, string package, Guid terminal, long revision );
	void EnsureWarehouse( Participants data, string unit, Guid container );
	Cargo AdjustWarehouse( Participants data, Actor actor, Command command, Guid container, long maxMass );
	Cargo[] Page( Participants data, Actor actor, Guid container, int offset, int limit );
	void Reconcile( string inventory );
}
internal interface ILogistics
{
	Guid DeliverPhysicalCargo( Guid operationId, string source, string package, Guid destination );
}
internal interface ICrafting
{
	Guid StartProduction( Actor actor, Guid operationId, Guid station, string recipe, Guid[] deliveredItems );
}
internal sealed class UnitError( string code ) : Exception( code );

