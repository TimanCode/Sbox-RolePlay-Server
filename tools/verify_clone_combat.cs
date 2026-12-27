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
	Check( classes.Length == 8 && Roleplay.CloneWeaponCatalog.All.Count == 17, "catalog" );
	foreach ( var kind in classes.Skip( 1 ) )
	{
		string[] actions = kind switch
		{
			"tool" => ["idle", "use"],
			"throw" => ["idle", "toss"],
			_ => ["idle", "aim", "fire", "aim_fire", "reload"]
		};
		foreach ( var action in actions )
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
				Check( (start.Position - bone.LocalTransform.Position).Length < .01f, $"{clip.Name} scale {bone.Name}" );
				if ( action is "idle" or "aim" )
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
		string hold = "hold_" + entry.HoldType + "_idle";
		Check( body.UseAnimGraph && (unarmed ? !rig.Weapon.IsValid() : Tag( hold ) &&
			rig.Weapon.Enabled && !rig.Weapon.Model.IsError), "idle / mounted model" );
		Clearance();
		Check( rig.Offhand.IsValid() == entry.Dual, "offhand" );
		Grip();
		foreach ( var pose in new[] { "Walk", "Run", "Crouch", "Idle" } )
		{
			tester.SetPose( pose );
			Step( 20 );
			Check( body.UseAnimGraph && (unarmed || Tag( hold )), pose );
			Grip();
		}
		tester.Aiming = true;
		Step( 16 );
		if ( !special ) hold = "hold_" + entry.HoldType + "_aim";
		Check( unarmed || Tag( hold ), "ADS" );
		Grip();
		Clearance();
		tester.Jump();
		tester.Fire();
		var tags = new HashSet<string>();
		string action = "action_" + entry.HoldType + (special ? entry.HoldType == "tool" ? "_use" : "_toss" : "_aim_fire");
		for ( int i = 0; i < 38; ++i )
		{
			if ( i == 10 && !special ) tester.Reload();
			Step( 1 );
			foreach ( var stage in new[] { "jump", "rise", "apex", "fall", "land_standing" } )
				if ( Tag( "air_" + stage ) ) tags.Add( stage );
			Check( body.UseAnimGraph && (unarmed || Tag( hold )), $"lost hold at {i}" );
			if ( i == 3 && !unarmed ) Check( Tag( action ), action );
			if ( i == 12 && entry.Support && !special ) Check( rig.SupportWeight is > 0 and < 1, "IK release" );
			if ( i == 18 && !special && !unarmed )
			{
				Check( Tag( "action_" + entry.HoldType + "_reload" ), "airborne reload" );
				Check( rig.SupportWeight == 0, "IK locked on reload" );
			}
			if ( i == 18 && entry.HoldType == "throw" ) Check( !rig.Weapon.Enabled, "grenade release" );
		}
		Check( tags.Count == 5, "air stages " + string.Join( ",", tags ) );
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
	tester.Equip( Roleplay.CloneWeapon.DC15A );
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
