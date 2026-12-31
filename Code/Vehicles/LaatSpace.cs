using System;

namespace Roleplay;

/// <summary>Root axes are forward, left, up. The imported meshes have different headings.</summary>
public sealed partial class LaatSpace : Component
{
	const string ModelPath = "models/vehicles/republic/laat_i/smd_import/laatspace.vmdl";
	internal const int Capacity = 14;
	internal const int Pilot = 1, Copilot = 2, Trooper = 3;
	public enum CabinMode { White, Red, Green, Off }
	[Sync( SyncFlags.FromHost )] public CabinMode Cabin { get; private set; }
	internal string CabinLabel => Cabin switch
	{
		CabinMode.White => "Белый",
		CabinMode.Red => "Красный",
		CabinMode.Green => "Зелёный",
		_ => "Выкл."
	};

	internal void CycleCabin( int station )
	{
		if ( !CanControlCabin( station ) ) return;
		Cabin = Cabin == CabinMode.Off ? CabinMode.White : Cabin + 1;
	}

	readonly CharacterMovement[] crew = new CharacterMovement[Capacity + 1];
	[Sync( SyncFlags.FromHost )] public int Occupied { get; private set; }
	[Sync( SyncFlags.FromHost )] public float Doors { get; private set; } = 1;
	[Sync( SyncFlags.FromHost )] public bool Opening { get; private set; } = true;
	[Sync( SyncFlags.FromHost )] public float Ramp { get; private set; } = 1;
	[Sync( SyncFlags.FromHost )] public bool RampOpening { get; private set; } = true;
	bool SideOpen => Opening && Doors >= .99f;
	bool RearOpen => RampOpening && Ramp >= .99f;
	[Sync( SyncFlags.FromHost )] public bool Landed { get; private set; } = true;
	[Sync( SyncFlags.FromHost )] public float Speed { get; private set; }
	[Sync( SyncFlags.FromHost )] public float Clearance { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Power { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Surface { get; private set; } = true;
	[Sync( SyncFlags.FromHost )] public bool Obstructed { get; private set; }
	internal int TroopCount
	{
		get
		{
			int count = 0;
			for ( int i = Trooper; i <= Capacity; i++ )
				if ( !Free( i ) ) count++;
			return count;
		}
	}
	internal bool Free( int place ) => (Occupied & (1 << place)) == 0;
	internal bool Driving( int place ) => place == Pilot || place == Copilot && Free( Pilot );
	internal bool Gunner( int place ) => place == Copilot || place == Pilot && Free( Copilot );
	internal bool Parked => Landed && Speed < 5;
	internal Vector3 Point( Vector3 local ) => WorldPosition + WorldRotation * local;

	internal static void Deploy( CharacterLab lab )
	{
		if ( lab.Scene.GetAllComponents<LaatSpace>().Any() ) return;
		// Find a clear pad beside the lab without overwriting hand-placed vehicles.
		foreach ( float radius in new[] { 650f, 1050f } )
		foreach ( float offset in new[] { 0f, -620f, 620f } )
		foreach ( float yaw in new[] { 0f, 180f, 90f, -90f } )
		{
			var rotation = Rotation.FromYaw( yaw );
			var center = lab.WorldPosition + rotation.Left * radius + rotation.Forward * offset;
			var floor = lab.Scene.Trace.Ray( center + Vector3.Up * 96, center + Vector3.Down * 96 ).Run();
			if ( !floor.Hit || floor.Normal.z < .99f ) continue;
			var pos = floor.EndPosition + Vector3.Up * 3;
			var pad = lab.Scene.Trace.Box( new Vector3( 890, 890, 320 ), pos + Vector3.Up * 160, pos + Vector3.Up * 161 ).Run();
			if ( pad.Hit || pad.StartedSolid ) continue;
			var go = new GameObject( false, "LAAT/i · Space" );
			go.WorldPosition = pos;
			go.WorldRotation = rotation;
			go.Components.Create<LaatSpace>();
			go.Enabled = true;
			if ( Networking.IsActive && !go.NetworkSpawn( new NetworkSpawnOptions { Owner = null, OwnerTransfer = OwnerTransfer.Fixed } ) )
				go.Destroy();
			return;
		}
		Log.Warning( "LAAT/i: no clear landing pad near CharacterLab" );
	}

	SkinnedModelRenderer skin, hatch;
	GameObject ramp;
	readonly BoxCollider[] gates = new BoxCollider[2];
	protected override void OnStart()
	{
		var model = Model.Load( ModelPath );
		var hull = new GameObject( GameObject, true, "LAAT collision" ) { NetworkMode = NetworkMode.Never };
		hull.LocalRotation = Rotation.FromYaw( 90 );
		hull.LocalPosition = Vector3.Zero;
		var collider = hull.Components.Create<ModelCollider>();
		collider.Static = true;
		collider.Model = model;
		for ( int i = 0; i < gates.Length; i++ )
		{
			var gate = gates[i] = hull.Components.Create<BoxCollider>();
			gate.Center = new Vector3( i == 0 ? 56 : -56, -12, 72 );
			gate.Scale = new Vector3( 5, 194, 118 );
			gate.Static = true;
			gate.Enabled = Doors < .95f;
		}
		// hatch.vmdl contains another copy of the entire ship collision mesh.
		// Use a single hinged deck plate for the moving ramp instead.
		ramp = new GameObject( GameObject, true, "LAAT ramp" ) { NetworkMode = NetworkMode.Never };
		ramp.LocalPosition = new Vector3( -95.45f, 0, 8.19f );
		ramp.LocalRotation = Rotation.FromPitch( 30 * (1 - Ramp) );
		var plate = ramp.Components.Create<BoxCollider>();
		plate.Static = true;
		plate.Center = new Vector3( -82, 0, 0 );
		plate.Scale = new Vector3( 164, 130, 10 );
		if ( Application.IsDedicatedServer ) return;
		CreateCabinLights();
		var visual = new GameObject( GameObject, true, "LAAT airframe" ) { NetworkMode = NetworkMode.Never };
		visual.LocalPosition = Vector3.Zero;
		visual.LocalRotation = Rotation.FromYaw( -90 );
		skin = visual.Components.Create<SkinnedModelRenderer>();
		skin.Model = model;
		skin.UseAnimGraph = false;
		hatch = visual.Components.Create<SkinnedModelRenderer>();
		hatch.Model = Model.Load( "models/vehicles/republic/laat_i/smd_import/hatch.vmdl" );
		hatch.UseAnimGraph = false;
		PoseDoors();
		previousOpening = Opening;
		previousRampOpening = RampOpening;
	}

	internal bool Near( CharacterMovement pawn ) => Entrance( pawn, out _, out _, out _ );

	internal bool Entrance( CharacterMovement pawn, out Vector3 threshold, out bool rear, out bool open )
	{
		threshold = default;
		rear = false;
		open = false;
		var p = WorldRotation.Inverse * (pawn.WorldPosition - WorldPosition);
		if ( p.z < (LowHover ? -52 : -25) || p.z > 55 ) return false;
		rear = p.x is >= -342 and <= -88 && Math.Abs( p.y ) <= 66;
		if ( !rear && (Math.Abs( p.x - 12 ) > 99 || Math.Abs( p.y ) > 155) ) return false;
		open = rear ? RearOpen : SideOpen;
		threshold = rear ? Point( new Vector3( -240, 0, 48 ) )
			: Point( new Vector3( Math.Clamp( p.x, -58, 92 ), p.y < 0 ? -56 : 56, 55 ) );
		var path = Scene.Trace.Ray( pawn.WorldPosition + Vector3.Up * 40, threshold )
			.IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		return !path.Hit && !path.StartedSolid;
	}

	bool AtEntrance( CharacterMovement pawn, bool requireOpen ) =>
		Entrance( pawn, out _, out _, out bool open ) && (!requireOpen || open);

	internal static Vector3 Station( int place ) => place switch
	{
		Pilot => new( 286, 0, 108 ),
		Copilot => new( 185, 0, 141 ),
		_ => new( 92 - (place - Trooper) / 2 * 30, place % 2 == 0 ? 31 : -31, 14 )
	};

	internal Rotation RiderRotation( int place )
	{
		if ( place < Trooper ) return WorldRotation;
		// Face the aisle in transit and the nearest exit when the doors open.
		float t = Doors * Doors * (3 - 2 * Doors);
		float inward = 90 + (Station( place ).x - 17) * .65f;
		return WorldRotation * Rotation.FromYaw( (place % 2 == 0 ? 1 : -1) * (90 * t - inward * (1 - t)) );
	}

	internal int Reserve( CharacterMovement pawn, int place )
	{
		int target = ReserveTarget( pawn, place );
		if ( target == 0 ) return 0;
		crew[target] = pawn;
		Occupied |= 1 << target;
		return target;
	}

	internal void Release( int place )
	{
		crew[place] = null;
		Occupied &= ~(1 << place);
	}

	IEnumerable<(Vector3 Door, Vector3 Outside)> Exits( float side )
	{
		if ( SideOpen )
		{
			foreach ( float sign in new[] { side, -side } )
			foreach ( float x in new[] { 16f, 58f, -26f, 98f, -68f } )
				yield return (new( x, 55 * sign, 44 ), new( x, 114 * sign, 36 ));
		}
		if ( !RearOpen ) yield break;
		foreach ( float x in new[] { -295f, -338f } )
		foreach ( float y in new[] { -39f, 0f, 39f } )
			yield return (new( -238, y, 44 ), new( x, y, 36 ));
	}

	internal bool ExitPoint( CharacterMovement pawn, out Vector3 position )
	{
		position = default;
		if ( !Parked && (pawn.StationId < Trooper || !LowHover) ) return false;
		float side = (pawn.WorldPosition - WorldPosition).Dot( WorldRotation.Left ) < 0 ? -1 : 1;
		foreach ( var (door, outside) in Exits( side ) )
		{
			var start = Point( outside );
			var floor = Scene.Trace.Ray( start, start + Vector3.Down * (Parked ? 64 : 88) ).IgnoreGameObjectHierarchy( GameObject ).Run();
			if ( !floor.Hit || floor.Normal.z < .8f ) continue;
			var pos = floor.EndPosition + Vector3.Up * 2;
			var path = Scene.Trace.Sphere( 12, Point( door ), pos + Vector3.Up * 44 )
				.IgnoreGameObjectHierarchy( GameObject ).Run();
			if ( path.Hit || path.StartedSolid ) continue;
			var test = Scene.Trace.Sphere( 16, pos + Vector3.Up * 17, pos + Vector3.Up * 57 ).Run();
			if ( test.Hit || test.StartedSolid || Scene.GetAllComponents<CharacterMovement>().Any( p => p != pawn && p.WorldPosition.Distance( pos ) < 36 ) ) continue;
			position = pos;
			return true;
		}
		return false;
	}
}
