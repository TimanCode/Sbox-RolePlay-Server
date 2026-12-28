// Run via sbox-cli run_csharp. This advances a private SceneModel by fixed 30 Hz steps.
var scene = new Scene();
using var scope = scene.Push();
try
{
	var go = new GameObject( true, "Combat preview" );
	var tester = go.Components.Create<Roleplay.CloneWardrobeTester>();
	var body = scene.GetAllComponents<SkinnedModelRenderer>().First( x => x.Model.ResourceName == "human" );
	var sm = body.SceneModel;
	var rig = tester.Rig;
	const float dt = 1f / 30;
	void Step( int count )
	{
		for ( int i = 0; i < count; ++i )
		{
			tester.AdvancePreview( dt );
			sm.Update( dt );
			tester.FinishPose( dt );
		}
	}

	int checks = 0, clips = 0;
	float worst = 0;
	// Conservative one-inch sections through the hard shell and the central breastplate.
	// This is a sampled clearance check for the fitted 501st outfit, not a physics collider.
	var helmet = Model.Load( "models/legion501/l501_helmet.vmdl" );
	var plate = Model.Load( "models/legion501/l501_chest.vmdl" );
	var widths = new Dictionary<(int, int), float>();
	var depths = new Dictionary<(int, int), float>();
	int Bin( float v ) => (int)Math.Round( v );
	foreach ( var vertex in helmet.GetVertices() )
	{
		var p = vertex.Position;
		var key = (Bin( p.x ), Bin( p.z ));
		widths[key] = Math.Max( widths.GetValueOrDefault( key ), Math.Abs( p.y ) );
	}
	foreach ( var vertex in plate.GetVertices() )
	{
		var p = vertex.Position;
		if ( Math.Abs( p.y ) > 6.3f || p.z < 44 || p.z > 56 ) continue;
		var key = (Bin( p.y ), Bin( p.z ));
		depths[key] = Math.Max( depths.GetValueOrDefault( key ), p.x );
	}
	void Clearance()
	{
		if ( !rig.Weapon.IsValid() || !rig.Weapon.Enabled ) return;
		var mount = rig.Weapon.WorldTransform;
		var head = helmet.Bones.Root.LocalTransform.ToWorld( sm.GetBoneWorldTransform( "head" ).ToLocal( mount ) );
		var torso = plate.Bones.GetBone( "spine_2" ).LocalTransform.ToWorld( sm.GetBoneWorldTransform( "spine_2" ).ToLocal( mount ) );
		foreach ( var vertex in rig.Weapon.Model.GetVertices() )
		{
			var h = head.PointToWorld( vertex.Position );
			var b = torso.PointToWorld( vertex.Position );
			if ( widths.TryGetValue( (Bin( h.x ), Bin( h.z )), out var width ) && Math.Abs( h.y ) < width )
				throw new Exception( $"{tester.Weapon} helmet at {h}" );
			if ( depths.TryGetValue( (Bin( b.y ), Bin( b.z )), out var depth ) && b.x < depth )
				throw new Exception( $"{tester.Weapon} plate at {b}" );
		}
		++checks;
	}
	void Check( bool ok, string detail )
	{
		if ( !ok ) throw new Exception( $"{tester.Weapon}: {detail}" );
		++checks;
	}
	bool Tag( string name ) => body.Animation.IsTagActive( name );
	const string folder = "models/animations/clone_combat/";
	const string skeleton = "models/citizen_human/animgraphs/human.skel";
	Check( body.Animation.Graph.IsValid && !Sandbox.Animation.Graph.Load( folder + "human_clone_combat.ag" ).IsError, "graph" );
	Check( tester.Wardrobe.LoadPreset( "l501_helmet,l501_chest,l501_legs,base_clone_belt".Split( ',' ) ), "501st" );
	tester.RefreshOutfit();
	var gloves = scene.GetAllComponents<SkinnedModelRenderer>().First( x => x.Model.ResourceName == "clone_undersuit_chest" );
	var classes = Roleplay.CloneWeaponCatalog.All.Select( x => x.HoldType ).Distinct().ToArray();
	Check( Roleplay.CloneWeaponCatalog.Get( Roleplay.CloneWeapon.DC15S ).Asset == "dc15a_carbine", "carbine" );
	var shell = scene.GetAllComponents<SkinnedModelRenderer>().First( x => x.Model.ResourceName == "l501_chest" );
	Check( shell.Model.Bones.AllBones.Count( b => b.Name.StartsWith( "finger_" ) ) >= 30, "articulated gloves" );
	Check( classes.Length == 8 && Roleplay.CloneWeaponCatalog.All.Count == 17, "catalog" );
	foreach ( var kind in classes.Skip( 1 ).Concat( new[] { "bandage", "spray", "injector" } ).Concat( Roleplay.CloneWeaponCatalog.Bf2HoldTypes ) )
	{
		string[] actions = kind switch
		{
			"tool" or "bandage" or "spray" or "injector" => ["idle", "use"],
			"rifle" => ["idle", "aim", "fire", "aim_fire", "aim_wide", "aim_wide_fire", "aim_carbine", "aim_carbine_fire", "reload"],
			"throw" => ["idle", "toss"],
			_ => ["idle", "aim", "fire", "aim_fire", "reload"]
		};
		foreach ( var action in actions.Concat( new[] { "walk", "run" } ) )
		{
			var clip = Sandbox.Animation.Clip.Load( folder + kind + "_" + action + ".anim" );
			Check( !clip.IsError && clip.SkeletonName == skeleton && MathF.Abs( clip.FrameRate - 30 ) < .001f && clip.FrameCount > 2, clip.Name );
			foreach ( var bone in clip.Skeleton.Bones )
			{
				var start = clip.GetLocalTransform( 0, bone.Index );
				var end = clip.GetLocalTransform( 1, bone.Index );
				var previous = start.Rotation;
				for ( int i = 1; i < clip.FrameCount; ++i )
				{
					var q = clip.GetLocalTransform( i / (clip.FrameCount - 1f), bone.Index ).Rotation;
					Check( MathF.Abs( (previous.Inverse * q).w ) > .9238f, $"rotation discontinuity {clip.Name} {bone.Name} {i}" );
					previous = q;
				}
				if ( kind == "heavy_hip" && action == "reload" && bone.Name == "pelvis" )
				{
					Check( clip.FrameCount == 139 && Math.Abs( start.Position.z - 34.84f ) < .02f &&
						Math.Abs( clip.GetLocalTransform( .5f, bone.Index ).Position.z - 28.64f ) < .02f &&
						(end.Position - start.Position).Length < .02f, "weighted squat" );
				}
				else Check( (start.Position - bone.LocalTransform.Position).Length < .01f, $"{clip.Name} scale {bone.Name}" );
				if ( action is "idle" or "aim" or "walk" or "run" or "aim_wide" or "aim_carbine" )
					Check( MathF.Abs( (start.Rotation.Inverse * end.Rotation).w ) > .9999f, $"{clip.Name} loop {bone.Name}" );
			}
			++clips;
		}
	}
	void Grip()
	{
		if ( !Roleplay.CloneWeaponCatalog.Get( tester.Weapon ).Support ) return;
		var hand = sm.GetBoneWorldTransform( "hand_L" );
		float error = (hand.PointToWorld( Roleplay.CloneWeaponRig.Palm ) - rig.SupportTarget).Length;
		worst = MathF.Max( worst, error );
		Check( rig.SupportWeight == 1 && error < .05f, $"support error {error}, weight {rig.SupportWeight}" );
		Check( (hand.Position - gloves.SceneModel.GetBoneWorldTransform( "hand_L" ).Position).Length < .01f, "bone merge" );
		Check( body.TryGetBoneTransformAnimation( "hand_R", out var wrist ) &&
			(wrist.Position - sm.GetBoneWorldTransform( "hand_R" ).Position).Length < .01f, "trigger wrist moved" );
		var finger = sm.GetBoneWorldTransform( "finger_middle_1_L" );
		Check( body.TryGetBoneTransformAnimation( "hand_L", out var original ) &&
			body.TryGetBoneTransformAnimation( "finger_middle_1_L", out var raw ) &&
			(original.ToLocal( raw ).Position - hand.ToLocal( finger ).Position).Length < .01f, "finger changed" );
	}
	foreach ( var entry in Roleplay.CloneWeaponCatalog.All )
	{
		cancellationToken.ThrowIfCancellationRequested();
		tester.Equip( entry.Id );
		tester.Aiming = false;
		tester.SetPose( "Idle" );
		Step( 30 );
		bool unarmed = entry.HoldType == "none";
		bool special = entry.HoldType is "throw" or "tool";
		string group = entry.Id switch
		{
			Roleplay.CloneWeapon.BactaBandage => "bandage",
			Roleplay.CloneWeapon.BactaSpray => "spray",
			Roleplay.CloneWeapon.BactaInjector => "injector",
			_ => entry.HoldType
		};
		bool wide = entry.Id is Roleplay.CloneWeapon.DC15X or Roleplay.CloneWeapon.WestarM5 or Roleplay.CloneWeapon.DC17m;
		bool carbine = entry.Id == Roleplay.CloneWeapon.DC15S;
		bool heavy = entry.Id == Roleplay.CloneWeapon.Z6;
		string hold = "hold_" + group + "_idle";
		Check( body.UseAnimGraph && (unarmed ? !rig.Weapon.IsValid() : Tag( hold ) &&
			rig.Weapon.Enabled && !rig.Weapon.Model.IsError), "idle / mounted model" );
		if ( !unarmed )
		{
			Check( body.TryGetBoneTransformAnimation( "finger_pinky_2_R", out var pinky ) &&
				(pinky.Position - sm.GetBoneWorldTransform( "finger_pinky_2_R" ).Position).Length < .01f,
				"authored little finger" );
		}
		Clearance();
		Check( rig.Offhand.IsValid() == entry.Dual, "offhand" );
		Grip();
		foreach ( var pose in new[] { "Walk", "Run", "Crouch", "Idle" } )
		{
			tester.SetPose( pose );
			Step( 20 );
			var locomotion = pose is "Walk" or "Run" ? $"hold_{group}_{pose.ToLowerInvariant()}" : hold;
			Check( body.UseAnimGraph && (unarmed || Tag( locomotion )), pose );
			Grip();
			if ( entry.Id == Roleplay.CloneWeapon.DC15A && pose is "Walk" or "Run" )
			{
				// Measure relative to the moving pelvis so a rigid torso riding the
				// lower-body locomotion cannot pass the test.
				Transform Relative( string name ) => sm.GetBoneWorldTransform( "pelvis" ).ToLocal( sm.GetBoneWorldTransform( name ) );
				var chest = Relative( "spine_2" );
				var wrist = Relative( "hand_R" );
				float twist = 0, sway = 0;
				for ( int i = 0; i < (pose == "Walk" ? 18 : 22); ++i )
				{
					Step( 1 );
					twist = Math.Max( twist, (chest.Rotation.Forward - Relative( "spine_2" ).Rotation.Forward).Length );
					sway = Math.Max( sway, (wrist.Position - Relative( "hand_R" ).Position).Length );
					Grip();
				}
				Check( twist > .05f && sway > .65f, $"{pose} torso {twist}, wrist {sway}" );
			}
		}
		tester.Aiming = true;
		Step( 16 );
		if ( !special ) hold = "hold_" + group + (wide ? "_aim_wide" : carbine ? "_aim_carbine" : "_aim");
		Check( unarmed || Tag( hold ), "ADS" );
		Grip();
		Clearance();
		if ( entry.Id is Roleplay.CloneWeapon.DC15A or Roleplay.CloneWeapon.DC15S )
		{
			// Check the original stock against the firing shoulder throughout a breath.
			// Both legacy meshes have their longitudinal axis along model +Y.
			var bounds = rig.Weapon.Model.Bounds;
			Check( MathF.Abs( bounds.Size.y - (carbine ? 25.197f : 49.606f) ) < .01f, "original barrel length" );
			for ( int i = 0; i < 90; ++i )
			{
				Step( 1 );
				var mount = rig.Weapon.WorldTransform;
				var bore = new Transform( mount.Position, mount.Rotation * entry.ModelRotation.Inverse );
				var shoulder = bore.PointToLocal( sm.GetBoneWorldTransform( "arm_upper_R" ).Position );
				var eye = bore.PointToLocal( sm.GetBoneWorldTransform( "eye_R" ).Position );
				var stock = new Vector3( bounds.Mins.y, carbine ? 0 : .2f, 1.1f );
				Check( (stock - shoulder).Length < 3.8f && stock.z < shoulder.z + 1.5f, $"shoulder {shoulder}" );
				Check( Math.Abs( eye.y - stock.y ) < 1.2f && eye.z > bounds.Maxs.z && eye.x > stock.x, $"visor {eye}" );
				if ( i % 5 == 0 ) Clearance();
				Grip();
			}
		}
		tester.Jump();
		tester.Fire();
		var tags = new HashSet<string>();
		string action = "action_" + group + (special ? entry.HoldType == "tool" ? "_use" : "_toss" : wide ? "_aim_wide_fire" : carbine ? "_aim_carbine_fire" : "_aim_fire");
		for ( int i = 0; i < 38; ++i )
		{
			if ( i == 10 && !special ) tester.Reload();
			Step( 1 );
			foreach ( var stage in new[] { "jump", "rise", "apex", "fall", "land_standing" } )
				if ( Tag( "air_" + stage ) ) tags.Add( stage );
			Check( body.UseAnimGraph && (unarmed || Tag( hold )), $"lost hold at {i}" );
			if ( i == 3 && !unarmed ) Check( Tag( action ), action );
			if ( i == 12 && entry.Support && !special && !heavy ) Check( rig.SupportWeight is > 0 and < 1, "IK release" );
			if ( i == 18 && !special && !unarmed )
			{
				Check( Tag( "action_" + entry.HoldType + "_reload" ), "airborne reload" );
				Check( rig.SupportWeight == (heavy ? 1 : 0), "reload IK" );
			}
			if ( i == 18 && entry.HoldType == "throw" ) Check( !rig.Weapon.Enabled, "grenade release" );
		}
		Check( tags.Count == 5, "air stages " + string.Join( ",", tags ) );
		if ( heavy )
		{
			// First 28 frames ran above. Check real mesh contact and brace throughout the swap.
			var vertices = rig.Weapon.Model.GetVertices();
			Step( 15 );
			var fixedMount = rig.Weapon.WorldTransform;
			for ( int i = 43; i <= 100; ++i )
			{
				var mount = rig.Weapon.WorldTransform;
				float bottom = vertices.Min( v => mount.PointToWorld( v.Position ).z );
				Check( bottom is >= 0 and < .05f && (mount.Position - fixedMount.Position).Length < .02f, $"plant {i}: {bottom}" );
				if ( i == 64 ) Check( rig.SupportWeight == 0, "power cell hand release" );
				Step( 1 );
			}
			Step( 12 );
			Check( Tag( "action_heavy_hip_reload" ) && rig.SupportWeight == 1, "two-handed lift" );
		}
		Step( 32 );
		Grip();
		tester.Datapad = true;
		Step( 1 );
		if ( entry.Support ) Check( rig.SupportWeight is > 0 and < 1, "pad release" );
		Step( 15 );
		Check( Tag( "pad_visible" ) && rig.SupportWeight == 0 && (unarmed || !rig.Weapon.Enabled), "draw" );
		Step( 30 );
		Check( Tag( "pad_idle" ) && rig.SupportWeight == 0, "pad idle" );
		tester.Datapad = false;
		Step( 8 );
		Check( Tag( "pad_holster" ) && (unarmed || !rig.Weapon.Enabled), "holster" );
		Step( 34 );
		Check( unarmed || (Tag( hold ) && rig.Weapon.Enabled), "resume" );
		Grip();
	}
	// Verify all 5 native BF2 HoldTypes on Human Citizen AnimGraph (both 501st Clone and bare Human Citizen).
	var bf2Cases = new[]
	{
		("bf2_rifle", Roleplay.CloneWeapon.DC15S),
		("bf2_heavy", Roleplay.CloneWeapon.DC15A),
		("bf2_pistol", Roleplay.CloneWeapon.DC17),
		("bf2_dual_pistol", Roleplay.CloneWeapon.DualDC17),
		("bf2_z6", Roleplay.CloneWeapon.Z6),
	};
	tester.UseBf2HoldTypes = true;
	foreach ( var (bf2Hold, wepId) in bf2Cases )
	{
		var entry = Roleplay.CloneWeaponCatalog.Get( wepId );
		Check( entry.Bf2HoldType == bf2Hold, $"bf2 mapping {bf2Hold}" );
		tester.Equip( wepId );
		tester.Aiming = false;
		tester.Datapad = false;
		tester.SetPose( "Idle" );
		Step( 24 );
		Check( body.UseAnimGraph && Tag( $"hold_{bf2Hold}_idle" ) && rig.Weapon.IsValid() && rig.Weapon.Enabled, $"{bf2Hold} idle" );
		Check( rig.Offhand.IsValid() == entry.Dual, $"{bf2Hold} offhand" );
		Grip();
		foreach ( var pose in new[] { "Walk", "Run", "Crouch", "Idle" } )
		{
			tester.SetPose( pose );
			Step( 18 );
			string expected = pose is "Walk" or "Run" ? $"hold_{bf2Hold}_{pose.ToLowerInvariant()}" : $"hold_{bf2Hold}_idle";
			Check( body.UseAnimGraph && Tag( expected ), $"{bf2Hold} {pose}" );
			Grip();
		}
		tester.Aiming = true;
		Step( 14 );
		Check( Tag( $"hold_{bf2Hold}_aim" ), $"{bf2Hold} aim" );
		Grip();
		tester.Fire();
		Step( 3 );
		Check( Tag( $"action_{bf2Hold}_aim_fire" ), $"{bf2Hold} aim_fire" );
		Step( 14 );
		tester.Reload();
		Step( 10 );
		Check( Tag( $"action_{bf2Hold}_reload" ), $"{bf2Hold} reload" );
		if ( entry.Support ) Check( rig.SupportWeight == 0, $"{bf2Hold} reload IK release" );
		Step( 78 );
		Grip();
	}
	// Bare Human Citizen (zero clone armor equipped) with BF2 HoldType on human_clone_combat.ag
	tester.Wardrobe.ClearAll();
	tester.RefreshOutfit();
	tester.Aiming = false;
	tester.SelectBf2HoldType( "bf2_rifle" );
	Step( 20 );
	Check( body.Model.ResourceName == "human" && body.UseAnimGraph && Tag( "hold_bf2_rifle_idle" ), "bare human citizen bf2_rifle" );
	tester.UseBf2HoldTypes = false;

	tester.Wardrobe.LoadPreset( "l501_helmet,l501_chest,l501_legs,base_clone_belt".Split( ',' ) );
	tester.RefreshOutfit();
	tester.Equip( Roleplay.CloneWeapon.DC15A );
	tester.Aiming = true;
	Step( 20 );
	foreach ( var direction in new[] { "n", "s", "e", "w" } )
	{
		var p = body.Animation.Parameters;
		p.Set( "land_type", direction );
		p.Set( "b_landing", true );
		for ( int i = 0; i < 5; i++ ) sm.Update( dt );
		Check( Tag( "air_land_" + direction ) && Tag( "hold_rifle_aim" ), "landing " + direction );
		p.Set( "b_landing", false );
		Step( 12 );
	}
	var camera = new GameObject( true, "Camera" ).Components.Create<CameraComponent>();
	camera.WorldPosition = new Vector3( 20, -40, 60 );
	camera.WorldRotation = Rotation.From( -7, 42, 0 );
	var view = new GameObject( true, "View" ).Components.Create<Roleplay.CloneViewmodelRig>();
	view.Present( camera, Roleplay.CloneWeapon.DualDC17, false, 120 );
	var pistols = view.GameObject.GetComponentsInChildren<ModelRenderer>( true ).ToArray();
	Check( pistols.Length == 2 && pistols.All( m => m.Enabled ), "dual viewmodel" );
	view.Fire();
	view.Present( camera, Roleplay.CloneWeapon.DualDC17, true, 0 );
	view.Reload();
	view.Present( camera, Roleplay.CloneWeapon.DualDC17, true, 0 );
	Check( pistols.All( m => camera.WorldTransform.ToLocal( m.WorldTransform ).Position.x > 0 ), "camera space" );
	view.Hide();
	Check( pistols.All( m => !m.Enabled ), "viewmodel hide" );
	// Drive the actual pawn presentation separately from the mannequin.
	var player = new GameObject( false, "Local pawn" );
	player.Components.Create<Roleplay.CloneWardrobe>();
	var pawn = player.Components.Create<Roleplay.CharacterMovement>();
	typeof(Roleplay.CharacterMovement).GetProperty( "Driver" ).SetValue( pawn, Connection.Local.Id );
	var controller = player.Components.Create<Roleplay.CharacterCamera>();
	var presentation = player.Components.Create<Roleplay.CharacterPresentation>();
	player.Enabled = true;
	const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
	void Call( Component c, string name ) => c.GetType().GetMethod( name, flags ).Invoke( c, null );
	void Mode( Roleplay.Locomotion mode ) => typeof(Roleplay.CharacterMovement).GetProperty( "Mode" ).SetValue( pawn, mode );
	Call( controller, "OnStart" );
	Call( presentation, "OnStart" );
	presentation.Equip( Roleplay.CloneWeapon.DC15A );
	var skin = player.GetComponentsInChildren<SkinnedModelRenderer>().First( x => x.Model.ResourceName == "human" );
	void Tick( int frames )
	{
		for ( int i = 0; i < frames; ++i )
		{
			Call( presentation, "OnUpdate" );
			skin.SceneModel.Update( dt );
			Call( presentation, "OnPreRender" );
		}
	}
	Tick( 30 );
	presentation.Fire();
	Tick( 3 );
	Check( skin.Animation.IsTagActive( "action_rifle_fire" ), "player fire" );
	Mode( Roleplay.Locomotion.Airborne );
	Tick( 9 );
	Check( skin.UseAnimGraph && skin.Animation.IsTagActive( "air_apex" ) &&
		skin.Animation.IsTagActive( "hold_rifle_idle" ), "player airborne hold" );
	Mode( Roleplay.Locomotion.Ladder );
	Tick( 5 );
	Check( !skin.UseAnimGraph && skin.Sequence.Name == "Climb_Idle", "ladder" );
	Mode( Roleplay.Locomotion.Grounded );
	Tick( 25 );
	Check( skin.UseAnimGraph && skin.Animation.IsTagActive( "hold_rifle_idle" ), "ladder exit" );
	typeof(Roleplay.CharacterMovement).GetProperty( "Life" ).SetValue( pawn, Roleplay.Life.Incapacitated );
	Tick( 3 );
	Check( !skin.UseAnimGraph && skin.Sequence.Name == "Swim_N", "incapacitated" );
	typeof(Roleplay.CharacterMovement).GetProperty( "Life" ).SetValue( pawn, Roleplay.Life.Alive );
	Tick( 25 );
	Check( skin.UseAnimGraph && skin.Animation.IsTagActive( "hold_rifle_idle" ), "recovery" );
	return new { checks, clips, weapons = Roleplay.CloneWeaponCatalog.All.Count - 1, classes, maxGripError = worst };

}
finally { scene.Destroy(); }
