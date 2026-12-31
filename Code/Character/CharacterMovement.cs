using System;

namespace Roleplay;

public enum Life { Alive, Incapacitated, Dead, Respawning }
public enum Occupancy { OnFoot, Entering, Seated, Exiting }
public enum Locomotion { Grounded, Airborne, Ladder, Ragdoll }
public enum Combat { Unarmed, Aiming }
public enum Gait { Idle, Walk, Run, Crouch }

public sealed partial class CharacterMovement : Component
{
	[Property] public float WalkSpeed { get; set; } = 60;
	[Property] public float RunSpeed { get; set; } = 185;
	internal bool Overloaded { get; set; }
	[Sync( SyncFlags.FromHost )] public string InventoryOutfit { get; internal set; } = "";
	internal Action Died { get; set; }
	[Property] public float ClimbSpeed { get; set; } = 95;
	[Property] public float Acceleration { get; set; } = 720;
	[Property] public float Braking { get; set; } = 820;
	[Property] public float TurnRate { get; set; } = 480;
	[Property] public float JumpSpeed { get; set; } = 285;
	internal Guid CharacterId { get; set; }
	[Sync( SyncFlags.FromHost )] public string CharacterNumber { get; internal set; }
	[Sync( SyncFlags.FromHost )] public string Service { get; internal set; }
	[Sync( SyncFlags.FromHost )] public string Callsign { get; internal set; }
	[Sync( SyncFlags.FromHost )] public Guid Driver { get; private set; }
	[Sync( SyncFlags.FromHost )] public uint Ack { get; private set; }
	[Sync( SyncFlags.FromHost )] public Vector3 Velocity { get; private set; }
	[Sync( SyncFlags.FromHost )] public Vector3 Wish { get; private set; }
	[Sync( SyncFlags.FromHost )] public Angles Aim { get; private set; }
	[Sync( SyncFlags.FromHost )] public Life Life { get; private set; }
	[Sync( SyncFlags.FromHost )] public Combat Combat { get; private set; }
	[Sync( SyncFlags.FromHost )] public Occupancy Seat { get; private set; }
	[Sync( SyncFlags.FromHost )] public Locomotion Mode { get; private set; }
	[Sync( SyncFlags.FromHost )] public Gait Gait { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Duck { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool DatapadOpen { get; private set; }
	public bool CanReadDatapad => !Carrying && Seat == Occupancy.OnFoot && Life == Life.Alive && !Unconscious && !Invisible
		&& Mode is not (Locomotion.Ragdoll or Locomotion.Ladder);

	public void SetDatapad( bool open )
	{
		if ( !Local ) return;
		if ( CharacterLab.Authority ) DatapadOpen = open && CanReadDatapad;
		else RequestDatapad( open );
	}

	[Rpc.Host]
	void RequestDatapad( bool open )
	{
		if ( Rpc.Caller == peer && Rpc.Caller?.Id == Driver )
			DatapadOpen = open && CanReadDatapad;
	}
	[Sync( SyncFlags.FromHost )] public bool Invisible { get; private set; }
	[Sync( SyncFlags.FromHost )] public int JailSeconds { get; private set; }
	bool flying;
	Vector3 origin;
	bool AdminMode( string mode ) => Administration.DedicatedAdministration.Active( peer, mode );
	public bool Local => !Application.IsDedicatedServer && Connection.Local?.Id == Driver;

	readonly HashSet<Guid> locks = new();
	Connection peer;
	Vector3 axes;
	int buttons;
	bool jump;
	float age, budget = 8;
	uint sequence, accepted;
	[Sync( SyncFlags.FromHost )] public bool Unconscious { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Limp { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool CallingMedic { get; private set; }
	Physiology simulation;
	Activity lastActivity;
	double elapsed, lastSpeed;
	CharacterController motor;
	public const int Run = 1, Crouch = 4, Jump = 8, AimButton = 16, Ascend = 32, Trigger = 64;

	internal void Bind( Connection connection, Physiology physiology, CharacterController controller )
	{
		peer = connection;
		Driver = peer.Id;
		simulation = physiology;
		simulation.Protected = () => AdminMode( "god" );
		motor = controller;
		ApplyCondition();
	}

	internal void Unbind()
	{
		LeaveAircraft();
		simulation.Protected = null;
		peer = null;
		ClearInput();
	}

	public void Restrict( Guid source, bool active )
	{
		if ( !CharacterLab.Authority ) return;
		if ( active ) locks.Add( source );
		else locks.Remove( source );
		ClearInput();
	}

	public void SetState( Life life, Occupancy seat )
	{
		if ( !CharacterLab.Authority ) return;
		if ( simulation != null && life != (Life)simulation.Body.Stage ) return;
		if ( life == Life.Dead && Life != Life.Dead ) Died?.Invoke();
		Life = life;
		Seat = seat;
		ClearInput();
	}

	void ClearInput()
	{
		axes = default;
		buttons = 0;
		jump = false;
	}

	Vector2 cameraOffset;

	public void Send( Vector3 move, Angles view, int flags, Vector2 offset = default )
	{
		if ( !Local ) return;
		if ( CharacterLab.Authority ) Receive( Connection.Local, ++sequence, move, view, flags, offset );
		else Submit( ++sequence, move, view, flags, offset );
	}

	[Rpc.Host( NetFlags.Unreliable )]
	void Submit( uint id, Vector3 move, Angles view, int flags, Vector2 offset ) => Receive( Rpc.Caller, id, move, view, flags, offset );

	void Receive( Connection caller, uint id, Vector3 move, Angles view, int flags, Vector2 offset )
	{
		if ( !CharacterLab.Authority || caller == null || caller != peer || caller.Id != Driver || budget < 1 ) return;
		budget--;
		if ( id <= accepted || id - accepted > 4096 || (flags & ~(Run | Crouch | Jump | AimButton | Ascend | Trigger)) != 0 ||
			!float.IsFinite( move.LengthSquared ) || move.LengthSquared > 1.001f || move.z != 0 ||
			!float.IsFinite( view.yaw ) || Math.Abs( view.yaw ) > 180 ||
			!float.IsFinite( view.pitch ) || Math.Abs( view.pitch ) > 89 || view.roll != 0 ) return;
		if ( !float.IsFinite( offset.x ) || !float.IsFinite( offset.y ) ) return;
		cameraOffset = new( Math.Clamp( offset.x, 0, 240 ), Math.Clamp( offset.y, 0, 38 ) );
		accepted = id;
		age = 0;
		axes = move;
		if ( !Unconscious ) Aim = view;
		buttons = flags;
		jump |= (flags & Jump) != 0;
	}

	float recovery;
	bool climbing;
	bool inJump;
	float jumpCooldown;

	public void KnockDown( float seconds )
	{
		if ( !CharacterLab.Authority || !float.IsFinite( seconds ) || seconds <= 0 ) return;
		recovery = Math.Clamp( seconds, 0.1f, 10 );
		ClearInput();
	}

	void ApplyCondition()
	{
		var b = simulation.Body;
		if ( Life != (Life)b.Stage || Unconscious != b.Unconscious )
		{
			SetState( (Life)b.Stage, Occupancy.OnFoot );
			climbing = inJump = false;
			recovery = 0;
			motor.Velocity = Vector3.Zero;
			elapsed = 0;
		}
		Unconscious = b.Unconscious;
		if ( !CanReadDatapad ) DatapadOpen = false;
		Limp = b.Limp;
		CallingMedic = b.Help;
	}

	protected override void OnFixedUpdate()
	{
		if ( !CharacterLab.Authority || peer == null ) return;
		motor ??= GetComponent<CharacterController>();
		ApplyCondition();
		var b = simulation.Body;
		var start = WorldPosition;
		bool jumped = false;
		float dt = Time.Delta;
		budget = Math.Min( 8, budget + dt * 65 );
		age += dt;
		recovery = Math.Max( 0, recovery - dt );
		jumpCooldown = Math.Max( 0, jumpCooldown - dt );
		var admin = Administration.DedicatedAdministration.Movement( peer );
		Invisible = admin.Hide && b.Alive && recovery == 0;
		var jail = admin.Jail;
		JailSeconds = jail == null ? 0 : Math.Max( 0, (int)Math.Ceiling( (jail.Until - DateTime.UtcNow).TotalSeconds ) );
		if ( StationId != 0 && (!Aircraft.IsValid() || Seat != Occupancy.Seated || jail != null || locks.Count > 0 || recovery > 0) )
			LeaveAircraft();
		if ( Aircraft.IsValid() )
		{
			if ( InBay )
			{
				MoveInBay( dt );
				UpdateGun( CanUseWeapon && b.CanFight && !DatapadOpen, dt );
			}
			Ack = accepted;
			elapsed += dt;
			if ( elapsed >= .25f )
			{
				simulation.Tick( elapsed, StationId < LaatSpace.Trooper ? Activity.Sit : Duck ? Activity.Crouch : Gait == Gait.Walk ? Activity.Walk : Activity.Idle );
				elapsed = 0;
			}
			return;
		}
		if ( loader.IsValid() && (Seat != Occupancy.Seated || jail != null || locks.Count > 0) ) LeaveLoader();
		if ( loader.IsValid() )
		{
			DriveLoader( age > 0.25f ? default : axes, dt );
			Ack = accepted;
			elapsed += dt;
			if ( elapsed >= 0.25f ) { simulation.Tick( elapsed, Activity.Idle ); elapsed = 0; }
			return;
		}
		if ( Seat == Occupancy.Seated ) LeaveLoader();
		if ( Carrying ) jump = false;
		bool fly = !Carrying && jail == null && admin.Fly && b.Alive && Seat == Occupancy.OnFoot && locks.Count == 0 && recovery == 0;
		if ( fly != flying )
		{
			if ( fly ) origin = WorldPosition;
			else WorldPosition = origin;
			flying = fly;
			motor.Enabled = !fly;
			motor.Velocity = Velocity = Wish = Vector3.Zero;
			climbing = inJump = false;
			elapsed = 0;
		}
		if ( flying )
		{
			if ( age > 0.25f ) ClearInput();
			jump = false;
			Ack = accepted;
			var direction = Aim.ToRotation() * axes + Vector3.Up *
				(((buttons & Ascend) != 0 ? 1 : 0) - ((buttons & Crouch) != 0 ? 1 : 0));
			Velocity = Wish = direction.Normal * ((buttons & Run) == 0 ? 320 : 750);
			WorldPosition += Velocity * dt;
			Mode = Locomotion.Airborne;
			Gait = Gait.Idle;
			elapsed += dt;
			if ( elapsed >= 0.1 )
			{
				simulation.Tick( elapsed, Activity.Idle );
				elapsed = 0;
			}
			return;
		}
		if ( jump && elapsed > 0 )
		{
			simulation.Tick( elapsed, lastActivity, ladderSpeed: lastSpeed );
			elapsed = 0;
			ApplyCondition();
			b = simulation.Body;
		}
		if ( jump && (jumpCooldown > 0 || !simulation.CanJump) ) jump = false;
		bool blocked = jail != null || locks.Count > 0 || (!b.Alive && !b.CanCrawl) || Seat != Occupancy.OnFoot || recovery > 0;
		if ( blocked || age > 0.25f ) ClearInput();
		Ack = accepted;
		Combat = b.CanFight && (buttons & AimButton) != 0 ? Combat.Aiming : Combat.Unarmed;
		Duck = !b.Alive || (buttons & Crouch) != 0 || Duck && Scene.Trace.Sphere( 16, WorldPosition + Vector3.Up * 32,
			WorldPosition + Vector3.Up * 56 ).IgnoreGameObjectHierarchy( GameObject ).Run().Hit;
		var dir = Rotation.FromYaw( Aim.yaw ) * axes;
		Gait = dir.IsNearlyZero() ? Gait.Idle : Duck ? Gait.Crouch :
			Combat != Combat.Aiming && (buttons & Run) != 0 && !Overloaded && simulation.CanRun ? Gait.Run : Gait.Walk;
		UpdateGun( !blocked && b.CanFight && CanReadDatapad && !DatapadOpen, dt );
		motor.Height = !b.Alive ? 34 : Duck ? 48 : 72;

		Wish = dir * (Gait switch { Gait.Run => RunSpeed, Gait.Crouch => WalkSpeed * 0.65f, _ => WalkSpeed });
		if ( HeavyGun ) Wish *= .75f;
		Wish *= b.Down ? 0.35f : simulation.Speed * (Gait == Gait.Run ? simulation.Effort : 1);
		var targetVelocity = Wish;
		if ( !climbing && (Combat == Combat.Aiming || GunRaised) )
			WorldRotation = Rotation.FromYaw( Aim.yaw );
		else if ( !inJump && !climbing && Gait != Gait.Idle )
		{
			float target = dir.EulerAngles.yaw;
			float yaw = WorldRotation.Angles().yaw;
			float delta = new Angles( 0, target - yaw, 0 ).Normal.yaw;
			float step = TurnRate * dt;
			float turn = delta * (1 - MathF.Exp( -15 * dt ));
			WorldRotation = Rotation.FromYaw( yaw + Math.Clamp( turn, -step, step ) );
			// Plant the feet before reversing. Aiming still allows full strafing.
			if ( Combat != Combat.Aiming && motor.IsOnGround )
				targetVelocity *= Math.Clamp( 1 + WorldRotation.Forward.Dot( dir.Normal ), 0, 1 );
		}

		var flat = motor.Velocity.WithZ( 0 );
		// Retain the motor's collision response without adding steering or braking in flight.
		var change = inJump ? Vector3.Zero : targetVelocity - flat;
		bool slowing = flat.Dot( change ) < 0;
		bool reversing = motor.IsOnGround && flat.Length > 10f && targetVelocity.Length > 10f
			&& flat.Normal.Dot( targetVelocity.Normal ) < -0.25f;
		// AAA weighted ground locomotion: armored troopers build step momentum smoothly on
		// walk starts & A<->D reversals instead of arcade-snapping across the floor like ice skates,
		// while keeping full responsive acceleration when sprinting.
		float accelRate = Gait == Gait.Run ? Acceleration : 290f;
		float brakeRate = reversing ? Braking * 0.78f : Braking;
		float rate = slowing ? brakeRate : accelRate;
		if ( !motor.IsOnGround ) rate *= 0.22f;
		// Ease the last part of each step without leaving a residual slide.
		float response = MathF.Max( 28f, change.Length * (Gait == Gait.Run ? 16f : 11f) );
		flat += change.Normal * Math.Min( change.Length, Math.Min( response, rate ) * dt );
		float z = motor.IsOnGround ? 0 : motor.Velocity.z;
		bool onLadder = !Carrying && simulation.CanRun && !inJump && !blocked && !Duck && !jump && (climbing || axes.x > 0) && TouchingLadder();
		if ( jump && (motor.IsOnGround || climbing) && !Duck )
		{
			z = JumpSpeed * simulation.Effort;
			jumped = true;
			inJump = true;
		}
		climbing = onLadder;
		jump = false;
		var velocity = climbing ? Vector3.Up * axes.x * ClimbSpeed : (blocked ? Vector3.Zero : flat).WithZ( z - 800 * dt );
		motor.Velocity = velocity.WithZ( 0 );
		if ( velocity.z > 0 && motor.IsOnGround ) motor.Punch( Vector3.Up * velocity.z );
		else motor.Velocity = velocity;
		motor.Move();
		Velocity = motor.Velocity;
		if ( inJump && motor.IsOnGround )
		{
			inJump = false;
			jumpCooldown = 0.25f;
		}
		if ( inJump ) Wish = Velocity.WithZ( 0 );
		var displacement = WorldPosition - start;
		bool moved = displacement.WithZ( 0 ).Dot( dir.Normal ) > dt && Gait != Gait.Idle;
		var activity = climbing ? Math.Abs( displacement.z ) > dt ? Activity.Ladder : Activity.Air :
			!motor.IsOnGround ? Activity.Air : !moved ? Duck ? Activity.Sit : Activity.Idle :
			b.Down ? Activity.Crawl : Duck ? Activity.Crouch : Gait == Gait.Run ? Activity.Run : Activity.Walk;
		if ( elapsed > 0 && activity != lastActivity )
		{
			simulation.Tick( elapsed, lastActivity, ladderSpeed: lastSpeed );
			elapsed = 0;
		}
		lastActivity = activity;
		lastSpeed = Math.Abs( displacement.z ) / Math.Max( 0.001f, dt * ClimbSpeed );
		elapsed += dt;
		if ( elapsed >= 0.1 || jumped )
		{
			simulation.Tick( elapsed, activity, jumped && displacement.z > 0, lastSpeed );
			elapsed = 0;
			ApplyCondition();
		}
		Mode = recovery > 0 || Life == Life.Dead ? Locomotion.Ragdoll : climbing ? Locomotion.Ladder :
			motor.IsOnGround ? Locomotion.Grounded : Locomotion.Airborne;
	}

	internal bool MoveNear( CharacterMovement target )
	{
		if ( !CharacterLab.Authority || flying || target.flying || locks.Count > 0 ||
			Life != Life.Alive || Seat != Occupancy.OnFoot || !motor.IsValid() ) return false;
		for ( int i = 0; i < 8; ++i )
		{
			var point = target.WorldPosition + Rotation.FromYaw( i * 45 ).Forward * 64;
			var floor = Scene.Trace.Ray( point + Vector3.Up * 40, point - Vector3.Up * 80 )
				.IgnoreGameObjectHierarchy( GameObject ).Run();
			if ( !floor.Hit || floor.StartedSolid || floor.Normal.z < 0.8f ) continue;
			var spawn = floor.EndPosition + Vector3.Up * 2;
			if ( Scene.Trace.Sphere( 16, spawn + Vector3.Up * 16, spawn + Vector3.Up * 56 )
				.IgnoreGameObjectHierarchy( GameObject ).Run().Hit ||
				Scene.GetAllComponents<CharacterMovement>().Any( p => p != this && p.WorldPosition.Distance( spawn ) < 40 ) ) continue;
			WorldPosition = spawn;
			motor.Velocity = Velocity = Wish = Vector3.Zero;
			ClearInput();
			return true;
		}
		return false;
	}

	bool TouchingLadder()
	{
		var start = WorldPosition + Vector3.Up * (climbing ? 2 : 24);
		var contact = Scene.Trace.Ray( start, start + Rotation.FromYaw( Aim.yaw ).Forward * 25 )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( !contact.Hit || !contact.GameObject.IsValid() || !contact.GameObject.Tags.Has( "ladder" ) ) return false;
		WorldRotation = Rotation.FromYaw( (-contact.Normal).EulerAngles.yaw );
		return true;
	}
}
