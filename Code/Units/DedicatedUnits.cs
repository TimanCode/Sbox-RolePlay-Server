using System;
using System.Linq;
using Roleplay.Administration;
using Roleplay.Persistence;
using Roleplay.Units;
using Sandbox.Utility;

namespace Roleplay;

internal interface IUnitPolicy
{
	event Action Changed;
	bool Known( string policy );
	bool Evaluate( Guid character, string rank, Units.Position position, Units.Definition definition, string right );
	bool Admit( Actor actor, Units.Command command );
	bool Confirmed( Actor actor, Units.Command command );
	long? AccountOf( Guid character );
	void Denied( Actor actor, Units.Command Command, string code );
}

internal record UnitIntent( Units.Command Command, int Offset );
internal record UnitReply( Units.Result Result, UnitPage Page );

public sealed partial class CharacterLab
{
	internal static Func<(Units.Definition[] Registry, IPersonnel Personnel, IUnitPolicy Policy, IInventory Inventory)> UnitConfiguration { get; set; }

	void InitializeUnits()
	{
		if ( registry == null ) return;
		try
		{
			if ( UnitConfiguration == null || !Application.IsDedicatedServer )
			{
				StartPersonnel();
				return;
			}
			var config = UnitConfiguration();
			StartUnits( config.Registry, config.Personnel, config.Policy, config.Inventory );
		}
		catch ( Exception error ) { Log.Error( error ); }
	}

	void StopUnits()
	{
		if ( units == null ) return;
		unitPolicy.Changed -= units.Refresh;
		units = null;
	}

	UnitService units;
	IUnitPolicy unitPolicy;
	internal event Action<UnitReply> UnitResponse;

	// Composition point for the approved registry and adapters. No sample units on live servers.
	internal void StartUnits( Units.Definition[] registry, IPersonnel personnel, IUnitPolicy policy, IInventory inventory )
	{
		if ( !Authority || !Application.IsDedicatedServer || units != null || policy == null ) return;
		FileSystem.Data.CreateDirectory( "units" );
		string Read( string path ) => FileSystem.Data.FileExists( "units/" + path ) ? FileSystem.Data.ReadAllText( "units/" + path ) : null;
		void Write( string path, string value ) => FileSystem.Data.WriteAllText( "units/" + path, value );
		var legacy = new CommitStore<Units.Snapshot>( Read, Write, x => Json.Serialize( x ), x => Json.Deserialize<Units.Snapshot>( x ),
			x => Json.Serialize( x ), x => Json.Deserialize<Envelope>( x ), x => Crc32.FromString( x ), journal: true );
		var store = new PostgresStore<Units.Snapshot>( "units", legacy.Load );
		unitPolicy = policy;
		units = new( registry, store, personnel, new ServerAccess( this ), inventory );
		unitPolicy.Changed += units.Refresh;
	}

	Actor ResolveUnitActor( Connection peer )
	{
		if ( peer == null || !sessions.TryGetValue( peer, out var session ) || session.Guest || !Current( session ) ) return null;
		if ( EditorPreview && peer == Connection.Local ) return new( new( session.Account, session.Token ), session.Character );
		if ( DedicatedAdministration.ContextFor( peer ) is not { } context || context.Account != session.Account ) return null;
		return new( context, session.Character );
	}

	sealed class ServerAccess( CharacterLab lab ) : IAccess, IWarehouseAccess
	{
		public bool OverrideWarehouse( Actor actor, bool manage ) =>
			DedicatedAdministration.Access?.Evaluate( actor.Account, manage ? AdminAction.WarehouseManage : AdminAction.WarehouseInspect ).Allowed == true;

		public Actor Online( Guid character ) => lab.ResolveUnitActor( lab.sessions.FirstOrDefault( p => p.Value.Character == character ).Key );
		public bool Current( Actor actor ) => actor != null && Online( actor.Character ) == actor;
		public bool KnownPolicy( string policy ) => lab.unitPolicy.Known( policy );
		public bool Evaluate( Guid id, string rank, Units.Position position, Units.Definition unit, string right ) =>
			lab.unitPolicy.Evaluate( id, rank, position, unit, right );
		public bool Administrative( Actor actor, string permission, Units.Command command )
		{
			return (EditorPreview || lab.CanAdminister( actor, permission, command ))
				&& lab.unitPolicy.Confirmed( actor, command );
		}
		public bool Admit( Actor actor, Units.Command command ) => lab.unitPolicy.Admit( actor, command );
		public void Denied( Actor actor, Units.Command c, string code ) => lab.unitPolicy.Denied( actor, c, code );
		public bool Archived( Guid character ) => lab.registry != null && lab.registry.Contains( character ) && lab.registry.Active( character ) == null;
	}

	internal void SendUnitIntent( UnitIntent intent ) => RequestUnits( Json.Serialize( intent ) );

	[Rpc.Host]
	void RequestUnits( string raw )
	{
		var peer = Rpc.Caller;
		if ( !Application.IsDedicatedServer || !Authority || units == null || raw == null || raw.Length > 4096
			|| ResolveUnitActor( peer ) is not { } actor ) return;
		UnitReply reply;
		try
		{
			var intent = Json.Deserialize<UnitIntent>( raw );
			// Inventory transfers must update the pawn and return a fresh bag through HandleBag.
			if ( stock != null && intent.Command?.Action is Units.Operation.Deposit or Units.Operation.Withdraw ) return;
			if ( intent.Command != null ) reply = new( units.Execute( actor, intent.Command ), null );
			else
			{
				if ( !unitPolicy.Admit( actor, null ) ) return;
				reply = new( new( "OK" ), units.Page( actor, intent.Offset ) );
				units.SubscribePage( actor, () => ClearUnitPage( peer ) );
			}
		}
		catch { reply = new( new( "PermissionDenied" ), null ); }
		using ( Rpc.FilterInclude( peer ) ) ReceiveUnits( Json.Serialize( reply ) );
	}

	void ClearUnitPage( Connection peer )
	{
		if ( peer.IsActive )
			using ( Rpc.FilterInclude( peer ) ) ReceiveUnits( null );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ReceiveUnits( string raw ) => UnitResponse?.Invoke( raw == null ? null : Json.Deserialize<UnitReply>( raw ) );
}


