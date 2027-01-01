using System;

namespace Roleplay;

public sealed class CharacterPresentation : Component
{
	CloneWardrobe wardrobe;
	public string Outfit => wardrobe?.Outfit ?? "";
	CharacterMovement pawn;
	CharacterCamera camera;
	SkinnedModelRenderer body;
	CloneOutfit uniform, ragdollUniform;
	DatapadGrip pad;
	internal bool DatapadReady => body.IsValid() && body.UseAnimGraph && body.Animation.IsValid
		&& body.Animation.IsTagActive( "pad_idle" );
	ModelPhysics ragdoll;
	string applied;
	string appliedInventory;
	float lastYaw, turnSpeed, lookYaw, lookPitch, aimWeight, combatLook, crouch, lastVertical, moveHold;
	HumanAnimation.StrafeState strafe;
	HumanAnimation.MotionState motion;
	float impact, landing, landingTime, jumpTime;
	string landingDirection = "standing";
	CloneWeaponRig weapons;
	CloneViewmodelRig viewmodel;
	readonly CloneAudio audio = new();
	bool fire, reload;
	[Sync( SyncFlags.FromHost )] public CloneWeapon Weapon { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool WeaponSafe { get; private set; }

	/// <summary>Cosmetic equip point for the host's inventory.</summary>
	public void Equip( CloneWeapon id )
	{
		if ( CharacterLab.Authority ) Weapon = CloneWeaponCatalog.Get( id ).Id;
	}

	public void SetWeaponSafe( bool safe )
	{
		if ( CharacterLab.Authority ) WeaponSafe = safe;
	}

	[ConCmd( "clone_weapon" )]
	static void PreviewWeapon( CloneWeapon weapon )
	{
		if ( !Game.IsEditor || Networking.IsActive ) return;
		foreach ( var p in Game.ActiveScene.GetAllComponents<CharacterPresentation>() )
			if ( p.pawn.IsValid() && p.pawn.Local ) p.Equip( weapon );
	}

	[ConCmd( "clone_safe" )]
	static void PreviewSafe( bool safe )
	{
		if ( !Game.IsEditor || Networking.IsActive ) return;
		foreach ( var p in Game.ActiveScene.GetAllComponents<CharacterPresentation>() )
			if ( p.pawn.IsValid() && p.pawn.Local )
			{
				p.pawn.SetCombatReady( !safe );
				p.SetWeaponSafe( safe );
			}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void BroadcastAction( bool isReload ) => QueueAction( isReload );

	internal void GunAction( bool isReload )
	{
		if ( Networking.IsActive ) BroadcastAction( isReload );
		else QueueAction( isReload );
	}

	TimeUntil shotVisible;
	internal bool Shooting => shotVisible > 0;

	void QueueAction( bool isReload )
	{
		shotVisible = isReload ? 0f : .16f;
		reload = isReload;
		fire = !isReload;
		if ( isReload ) CloneAudio.PlayReloadStart( Weapon, WorldPosition + Vector3.Up * 50f );
		if ( !viewmodel.IsValid() ) return;
		if ( isReload ) viewmodel.Reload();
		else viewmodel.Fire();
	}

	internal void PresentViewmodel( CameraComponent target, bool firstPerson )
	{
		if ( !firstPerson || !pawn.CanUseWeapon || pawn.DatapadOpen || Weapon == CloneWeapon.None )
		{
			viewmodel?.Hide();
			return;
		}
		if ( !viewmodel.IsValid() )
		{
			var go = new GameObject( GameObject, true, "Local viewmodel" );
			go.NetworkMode = NetworkMode.Never;
			viewmodel = go.Components.Create<CloneViewmodelRig>();
		}
		viewmodel.Present( target, Weapon, pawn.Combat == Combat.Aiming, pawn.Velocity.WithZ( 0 ).Length, WeaponSafe );
	}

	Locomotion previousMode;
	public float Stance => Math.Max( crouch, landing );

	public void Wear( string model )
	{
		var equipment = GetComponent<CloneWardrobe>();
		if ( string.IsNullOrEmpty( model ) ) equipment?.ClearAll();
		else equipment?.Equip( model );
	}

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer ) return;
		pawn = GetComponent<CharacterMovement>();
		lastYaw = WorldRotation.Angles().yaw;
		previousMode = pawn.Mode;
		crouch = pawn.Duck ? 1 : 0;
		camera = GetComponent<CharacterCamera>();
		var visual = new GameObject( GameObject, true, "Human" );
		visual.NetworkMode = NetworkMode.Never;
		visual.LocalPosition = Vector3.Zero;
		visual.LocalRotation = Rotation.Identity;
		body = visual.Components.Create<SkinnedModelRenderer>();
		wardrobe = GetComponent<CloneWardrobe>();
		uniform = new CloneOutfit( body );
		HumanAnimation.Bind( body, HumanAnimation.CombatGraph );
		weapons = new CloneWeaponRig( body );
	}

	Clothing[] VisibleOutfit()
	{
		var items = wardrobe?.GetEquipped() ?? [];
		if ( string.IsNullOrEmpty( pawn.InventoryOutfit ) ) return items;
		var worn = pawn.InventoryOutfit.Split( '|' ).Select( CloneWardrobe.Resolve ).Where( c => c != null ).ToArray();
		var slots = worn.Select( CloneWardrobe.Slot ).ToHashSet();
		return [.. items.Where( item => !slots.Contains( CloneWardrobe.Slot( item ) ) ), .. worn];
	}

	GameObject heldBox;

	protected override void OnUpdate()
	{
		if ( !body.IsValid() ) return;
		if ( pawn.Carrying && !pawn.Invisible && pawn.Life == Life.Alive )
		{
			if ( !heldBox.IsValid() )
			{
				heldBox = new GameObject( false, "Cargo" );
				heldBox.NetworkMode = NetworkMode.Never;
				heldBox.WorldScale = new Vector3( 0.4f, 0.55f, 0.36f );
				var model = heldBox.Components.Create<ModelRenderer>();
				model.Model = Model.Cube;
				model.Tint = new Color( 0.62f, 0.39f, 0.18f );
				heldBox.Enabled = true;
			}
			heldBox.WorldPosition = WorldPosition + WorldRotation.Forward * 23 + Vector3.Up * (pawn.Duck ? 25 : 39);
			heldBox.WorldRotation = WorldRotation;
		}
		else if ( heldBox.IsValid() ) heldBox.Destroy();
		if ( applied != Outfit || appliedInventory != pawn.InventoryOutfit )
		{
			applied = Outfit;
			appliedInventory = pawn.InventoryOutfit;
			var items = VisibleOutfit();
			uniform.Dress( items );
			if ( ragdoll.IsValid() ) ragdollUniform.Dress( items );
		}
		if ( pawn.Mode == Locomotion.Ragdoll && !ragdoll.IsValid() )
		{
			var visual = new GameObject( true, "Local ragdoll" );
			visual.NetworkMode = NetworkMode.Never;
			visual.WorldTransform = WorldTransform;
			var skin = visual.Components.Create<SkinnedModelRenderer>();
			ragdollUniform = new CloneOutfit( skin );
			ragdollUniform.Dress( VisibleOutfit() );
			ragdoll = visual.Components.Create<ModelPhysics>();
			ragdoll.Renderer = skin;
			ragdoll.Model = body.Model;
			ragdoll.CopyBonesFrom( body, true );
		}
		if ( pawn.Mode != Locomotion.Ragdoll && ragdoll.IsValid() )
		{
			ragdollUniform.SetVisible( false );
			ragdoll.GameObject.Destroy();
			ragdoll = null;
			ragdollUniform = null;
		}
		uniform.SetVisible( !pawn.Invisible && pawn.Mode != Locomotion.Ragdoll && (!pawn.Local || !camera.HideBody) );
		weapons.Equip( pawn.Aircraft.IsValid() && !pawn.FreeInBay ? CloneWeapon.None : Weapon );
		AnimateMovement();
		fire = reload = false;
		if ( pawn.DatapadOpen && !pad.IsValid() )
		{
			var tablet = GameObject.Clone( "models/items/datapad/datapad.prefab" );
			tablet.NetworkMode = NetworkMode.Never;
			tablet.SetParent( body.GameObject, false );
			pad = tablet.GetComponent<DatapadGrip>();
		}
		if ( pad.IsValid() )
		{
			pad.GameObject.Enabled = pawn.CanReadDatapad && body.UseAnimGraph;
		}
		// Sequence playback and the locomotion graph share the renderer's clock.
		if ( body.UseAnimGraph && body.PlaybackRate != 1 ) body.PlaybackRate = 1;
		audio.Update( Scene, GameObject, pawn, Weapon, WeaponSafe, Shooting, Muzzle() ?? WorldPosition + Vector3.Up * 50f, Time.Delta );
	}

	internal Vector3? Muzzle( bool left = false )
	{
		var gun = viewmodel.IsValid() ? (left ? viewmodel.Offhand : viewmodel.Weapon) : null;
		if ( !gun.IsValid() || !gun.Enabled ) gun = left ? weapons?.Offhand : weapons?.Weapon;
		if ( !gun.IsValid() || !gun.Enabled ) return null;
		return CloneWeaponCatalog.Get( Weapon ).SocketWorld( gun.Model, gun.WorldTransform, "muzzle" );
	}

	internal (Vector3 Start, Vector3 End, bool Hit, Vector3 Normal, bool Character, CloneWeapon Gun, bool Left)? PendingShot;

	protected override void OnPreRender()
	{
		if ( !body.IsValid() ) return;
		if ( !pawn.CanUseWeapon ) weapons.Reset();
		else weapons.Update( Time.Delta, pawn.DatapadOpen );
		if ( PendingShot is { } shot )
		{
			PendingShot = null;
			var start = shot.Start == shot.End || Weapon != shot.Gun ? shot.Start : Muzzle( shot.Left ) ?? shot.Start;
			PlasmaBolt.Fire( start, shot.End, shot.Hit, shot.Normal, shot.Gun, shot.Character );
			CloneAudio.PlayFire( shot.Gun, start );
		}
		if ( weapons.HasFinalPose ) uniform.MergeFinalPose();
	}

	void PlayClip( string name, float start = 0, bool loop = false, float rate = 1 )
	{
		if ( !body.UseAnimGraph && body.Sequence.Name == name ) return;
		body.UseAnimGraph = false;
		body.Sequence.Blending = true;
		body.Sequence.Name = name;
		body.Sequence.Looping = loop;
		body.Sequence.PlaybackRate = rate;
		body.Sequence.TimeNormalized = start;
	}

	void UpdateLanding( float dt, bool grounded )
	{
		landingTime = Math.Max( 0, landingTime - dt );
		if ( !grounded || pawn.Duck ) landingTime = 0;
		else if ( previousMode == Locomotion.Airborne && lastVertical < -105 )
		{
			var flat = pawn.Velocity.WithZ( 0 );
			float forward = flat.Dot( WorldRotation.Forward );
			float right = flat.Dot( WorldRotation.Right );
			landingDirection = flat.Length < 30 ? "standing" :
				Math.Abs( forward ) >= Math.Abs( right ) ? (forward >= 0 ? "n" : "s") : (right >= 0 ? "e" : "w");
			landingTime = landingDirection == "standing" ? .33f : .16f;
		}
	}

	float prone;
	void AnimateMovement()
	{
		float dt = Time.Delta;
		if ( dt <= 0 ) return;
		if ( pawn.Aircraft.IsValid() && pawn.StationId is LaatSpace.Pilot or LaatSpace.Copilot )
		{
			PlayClip( "SitPose_Default", loop: true );
			return;
		}
		bool down = pawn.Life == Life.Incapacitated;
		if ( down || pawn.Mode != Locomotion.Grounded ) motion = default;
		if ( down || prone > 0 )
		{
			prone = Math.Clamp( prone + dt * (down ? 3 : -2), 0, 1 );
			body.GameObject.LocalRotation = Rotation.FromPitch( -8 * prone );
			body.GameObject.LocalPosition = new Vector3( -4, 0, -23 ) * prone;
			if ( down )
			{
				PlayClip( "Swim_N", 0.2f, true, 0.45f );
				body.Sequence.PlaybackRate = pawn.Velocity.WithZ( 0 ).Length > 1 ? 0.45f : 0;
				previousMode = pawn.Mode;
				landingTime = 0;
				return;
			}
		}
		bool grounded = pawn.Mode == Locomotion.Grounded;
		if ( pawn.Mode == Locomotion.Ladder )
		{
			string clip = pawn.Velocity.z > 1 ? "Climb_Up" : pawn.Velocity.z < -1 ? "Climb_Down" : "Climb_Idle";
			PlayClip( clip, loop: true );
			landingTime = 0;
			lastVertical = 0;
			previousMode = pawn.Mode;
			lastYaw = WorldRotation.Angles().yaw;
			turnSpeed = 0;
			return;
		}
		if ( !body.UseAnimGraph ) body.UseAnimGraph = true;
		bool aiming = pawn.Combat == Combat.Aiming;
		float blend = 1 - MathF.Exp( -22 * dt );
		float yaw = WorldRotation.Angles().yaw;
		float delta = new Angles( 0, lastYaw - yaw, 0 ).Normal.yaw;
		lastYaw = yaw;
		bool stationary = grounded && pawn.Gait == Gait.Idle && pawn.Velocity.WithZ( 0 ).Length < 5;
		turnSpeed = stationary ? turnSpeed + (delta / dt - turnSpeed) * blend : 0;

		bool takeoff = previousMode == Locomotion.Grounded && pawn.Mode == Locomotion.Airborne && pawn.Velocity.z > 0;
		jumpTime = takeoff ? .09f : Math.Max( 0, jumpTime - dt );
		UpdateLanding( dt, grounded );
		if ( grounded && previousMode == Locomotion.Airborne )
			impact = Math.Clamp( -lastVertical / 850, 0, 0.4f );
		previousMode = pawn.Mode;
		lastVertical = pawn.Velocity.z;
		landing += (impact - landing) * (1 - MathF.Exp( -24 * dt ));
		impact *= MathF.Exp( -10 * dt );
		crouch += Math.Clamp( (pawn.Duck ? 1 : 0) - crouch, -4 * dt, 5 * dt );
		// Relax the neck when the camera moves behind the character.
		var active = pawn.CanUseWeapon ? Weapon : CloneWeapon.None;
		bool sprintTucked = active == CloneWeapon.DC15S && !aiming && !Shooting && !fire
			&& body.UseAnimGraph && body.Animation.IsValid
			&& (body.Animation.IsTagActive( "carry_dc15s_sprint" ) || body.Animation.IsTagActive( "carry_dc15s_sprint_diag" ));
		bool combatReadyAim = active != CloneWeapon.None && !pawn.DatapadOpen && !pawn.Reloading && !sprintTucked
			&& (aiming || !WeaponSafe || Shooting || fire);
		float relative = new Angles( 0, pawn.Aim.yaw - yaw, 0 ).Normal.yaw;
		float follow = (aiming || combatReadyAim) ? 1 : Math.Clamp( (135 - Math.Abs( relative )) / 60, 0, 1 );
		float limit = aiming ? 45 : stationary ? 40 : 20;
		lookYaw += (Math.Clamp( relative, -limit, limit ) * follow - lookYaw) * blend;
		lookPitch += (Math.Clamp( pawn.Aim.pitch, -68, 68 ) * follow - lookPitch) * blend;
		aimWeight += ((aiming ? 0.65f : 0) - aimWeight) * blend;
		combatLook += ((combatReadyAim ? 1f : 0f) - combatLook) * blend;
		if ( !body.UseAnimGraph || !body.Animation.IsValid ) return;

		var parameters = body.Animation.Parameters;
		parameters.Set( "move_rotationspeed", Math.Clamp( turnSpeed * 0.4f, -120, 120 ) );
		parameters.Set( "duck", Stance );
		HumanAnimation.Air( parameters, grounded, jumpTime > 0 && !grounded, pawn.Velocity.z, landingTime > 0, landingDirection );
		if ( grounded && active is CloneWeapon.DC15S or CloneWeapon.Z6 )
		{
			HumanAnimation.GroundMotion( parameters, WorldRotation, pawn.Velocity, pawn.Wish, dt, ref motion );
			moveHold = 0;
		}
		else
		{
			motion = default;
			var wish = grounded ? pawn.Velocity.WithZ( 0 ) : pawn.Wish;
			HumanAnimation.Motion( parameters, WorldRotation, pawn.Velocity, wish );
			float moveSpeed = pawn.Velocity.WithZ( 0 ).Length;
			moveHold = moveSpeed >= 12 ? 0.45f : Math.Max( 0, moveHold - dt );
			parameters.Set( "combat_intent_speed", grounded && moveHold > 0 ? pawn.Wish.WithZ( 0 ).Length : moveSpeed );
		}
		var gesture = pawn.HeadGesture();
		HumanAnimation.Look( parameters, lookYaw, lookPitch, aimWeight, 0.8f );
		if ( gesture != Vector2.Zero )
		{
			parameters.Set( "aim_head_yaw", lookYaw + gesture.x );
			parameters.Set( "aim_head_pitch", lookPitch + gesture.y );
		}
		HumanAnimation.Weapon( parameters, active, aiming, fire, reload, pawn.DatapadOpen && pawn.CanReadDatapad, combatLook, WeaponSafe );
		HumanAnimation.StrafeAim( body, pawn.Reloading ? CloneWeapon.None : active, dt, ref strafe );
	}

	protected override void OnDestroy()
	{
		audio.Dispose();
		if ( heldBox.IsValid() ) heldBox.Destroy();
		if ( ragdoll.IsValid() ) ragdoll.GameObject.Destroy();
	}
}
