using System.Linq;
using System;
using System.Collections.Generic;

namespace Roleplay;

public record OwnerLife( Guid Death, double Wait, double Vitality, bool Stable, bool Help, double Bleeding, double Capacity, bool SpawnFailed );

public sealed class CharacterStats : Component
{
	internal Physiology Simulation { get; private set; }
	internal OwnerLife Status { get; private set; }
	double nextFrame, nextRequest;
	internal LabSave SaveLab() => Simulation.Save();

	StatsService service;
	StatUpdateScheduler scheduler;
	Connection viewer;
	StatsStream owner;
	readonly StatsCache cache = new();
	bool bound, dirty, full;
	double nextResync;

	internal void Bind( Guid character, Connection peer, StatUpdateScheduler updates, LabSave saved, bool restart )
	{
		if ( !CharacterLab.Authority ) return;
		service = new( character, LabRules.ProfileForLab(), () => RealTime.NowDouble,
			( request, write ) => CharacterLab.Authority && !request.Admin && request.Actor == "lab" );
		if ( saved != null ) service.Load( saved.Stats, restart, DateTime.UtcNow );
		Simulation = new( service, new(), saved );
		scheduler = updates;
		scheduler.Register( service );
		viewer = peer;
		owner = new( character, Projection.Owner, () => viewer == peer, Enum.GetValues<StatId>() );
		service.Changed += OnChange;
		full = true;
	}

	void OnChange( StatEvent change ) => dirty = true;
	internal Checkpoint Save() => service.Save();
	internal long DebugRevision => service.Revision;
	public IStatsReader Reader => CharacterLab.Authority ? service : null;
	public bool TryGetOwnerValue( StatId id, out double value ) => cache.TryGet( id, out value );

	public Receipt LabCommand( params Command[] commands )
	{
		if ( !CharacterLab.Authority || service == null || !Game.IsEditor || Networking.IsActive )
			return new( Outcome.Denied, 0 );
		var result = service.Apply( new( "lab", Guid.NewGuid(), Guid.NewGuid(), "character_lab" ), commands );
		if ( result.Status == Outcome.Ok && commands.Any( c => c.Kind is ActionKind.Adjust or ActionKind.Restore ) )
			Simulation.Refresh( commands.Any( c => c.Stat == StatId.Health && c.Amount < 0 ) );
		return result;
	}

	protected override void OnUpdate()
	{
		if ( !CharacterLab.Authority || service == null || RealTime.NowDouble < nextFrame && !full ) return;
		nextFrame = RealTime.NowDouble + 0.1;
		var b = Simulation.Body;
		service.Read( StatId.Stamina, out var stamina );
		var status = new OwnerLife( b.Stage == Transition.Dead ? b.Episode : default, Math.Ceiling( b.Wait ),
			Math.Ceiling( b.Vitality ), b.Stable, b.Help, b.Bleeding, stamina.Maximum, spawnFailed );
		if ( !dirty && !full && status == lastStatus ) return;
		var local = viewer == Connection.Local;
		var frame = owner.Build( service, full || status != lastStatus, hudPrecision: !local );
		lastStatus = status;
		dirty = full = false;
		if ( frame == null ) return;
		if ( local ) Accept( frame, status );
		else
		{
			using ( Rpc.FilterInclude( viewer ) ) Deliver( Json.Serialize( frame ), frame.BaseRevision == 0 ? Json.Serialize( status ) : "" );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void Deliver( string payload, string life ) => Accept( Json.Deserialize<StatsFrame>( payload ), string.IsNullOrEmpty( life ) ? Status : Json.Deserialize<OwnerLife>( life ) );

	bool spawnFailed;
	OwnerLife lastStatus;
	internal void RequestLifeAction()
	{
		if ( Status == null ) return;
		var id = Guid.NewGuid();
		if ( CharacterLab.Authority ) Handle( Connection.Local, Status.Death, id );
		else Request( Status.Death, id );
	}

	[Rpc.Host]
	void Request( Guid death, Guid id ) => Handle( Rpc.Caller, death, id );

	void Handle( Connection caller, Guid death, Guid id )
	{
		if ( !CharacterLab.Authority || caller == null || caller != viewer || RealTime.NowDouble < nextRequest ) return;
		nextRequest = RealTime.NowDouble + 0.5;
		if ( death == default ) Simulation.Confirm( id, LabAction.Help );
		else
		{
			var lab = Scene.GetAllComponents<CharacterLab>().FirstOrDefault();
			var b = Simulation.Body;
			if ( b.Stage != Transition.Dead || b.Wait > 0 || death != b.Episode ) return;
			spawnFailed = !lab.IsValid() || !lab.Respawn( GetComponent<CharacterMovement>(), Simulation, death, id );
		}
	}

	void Accept( StatsFrame frame, OwnerLife status )
	{
		if ( !bound && frame.BaseRevision == 0 )
		{
			cache.Bind( frame.Character, Projection.Owner, frame.Stream );
			bound = true;
		}
		if ( !bound || !cache.Receive( frame ) ) Resync();
		else Status = status;
	}

	[Rpc.Host]
	void Resync()
	{
		if ( !CharacterLab.Authority || Rpc.Caller != viewer || RealTime.NowDouble < nextResync ) return;
		nextResync = RealTime.NowDouble + 1;
		full = true;
	}

	protected override void OnDestroy()
	{
		if ( service != null )
		{
			scheduler.Remove( service );
			service.Changed -= OnChange;
		}
		cache.Bind( default, default, default );
	}
}
