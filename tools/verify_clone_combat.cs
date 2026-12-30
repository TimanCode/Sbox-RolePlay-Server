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
	Check( classes.Length == 9 && Roleplay.CloneWeaponCatalog.All.Count == 17, "catalog" );
	bool Blaster( string kind ) => kind is "rifle" or "heavy_rifle" or "heavy_hip" or "pistol" or "dual_pistol";
	// Walrus stand poses, in inches and degrees. Stagger is left ankle minus right ankle.
	(float drop, float dx, float dy, float yawL, float yawR, float kneeL, float kneeR) Stance( string kind, bool aim ) =>
		kind switch
		{
			"rifle" => (2.346f, 21.204f, 13.909f, -14.134f, -69.794f, 33.62f, 32.75f),
			"heavy_rifle" => (1.896f, 21.083f, 13.893f, -14.303f, -69.68f, 26.51f, 32.17f),
			"heavy_hip" when aim => (4.874f, 31.366f, 16.115f, -17.341f, -74.487f, 37.68f, 34.19f),
			"heavy_hip" => (6.057f, 31.784f, 13.741f, -16.802f, -74.339f, 38.32f, 60.73f),
			"pistol" => (1.995f, -19.273f, 16.944f, 49.466f, 8.223f, 24.55f, 28.05f),
			"dual_pistol" => (2.346f, 21.206f, 13.909f, -14.134f, -69.793f, 32.91f, 33.41f),
			_ => throw new ArgumentException( kind )
		};
	foreach ( var kind in classes.Skip( 1 ).Concat( new[] { "bandage", "spray", "injector" } ) )
	{
		string[] actions = kind switch
		{
			"tool" or "bandage" or "spray" or "injector" => ["idle", "use"],
			"throw" => ["idle", "toss"],
			_ => ["idle", "aim", "fire", "aim_fire", "reload"]
		};
		if ( Blaster( kind ) ) actions = actions.Concat( new[] { "safe", "safe_walk", "safe_run" } )
			.Concat( kind == "heavy_hip" ? new[] { "crouch_walk", "safe_crouch_walk" } : Array.Empty<string>() )
			.Concat( actions.Concat( new[] { "safe" } ).Select( a => a + "_upper" ) ).ToArray();
		foreach ( var action in actions.Concat( new[] { "walk", "run" } ) )
		{
			bool standing = Blaster( kind ) && action is "idle" or "aim" or "safe";
			var clip = Sandbox.Animation.Clip.Load( folder + kind + "_" + action + ".anim" );
			Check( !clip.IsError && clip.SkeletonName == skeleton && MathF.Abs( clip.FrameRate - 30 ) < .001f && clip.FrameCount > 2, clip.Name );
			foreach ( var bone in clip.Skeleton.Bones )
			{
				var start = clip.GetLocalTransform( 0, bone.Index );
				var end = clip.GetLocalTransform( 1, bone.Index );
				var previous = start.Rotation;
				bool bindLeg = !standing && Blaster( kind ) && (bone.Name == "pelvis" || bone.Name.StartsWith( "leg_" ) ||
					bone.Name.StartsWith( "ankle_" ) || bone.Name.StartsWith( "ball_" ) || bone.Name.StartsWith( "foot_" ));
				for ( int i = 1; i < clip.FrameCount; ++i )
				{
					var pose = clip.GetLocalTransform( i / (clip.FrameCount - 1f), bone.Index );
					var q = pose.Rotation;
					if ( !(MathF.Abs( (previous.Inverse * q).w ) > .9238f) )
						throw new Exception( $"rotation discontinuity {clip.Name} {bone.Name} {i}" );
					if ( bindLeg && ((pose.Position - bone.LocalTransform.Position).Length >= .01f ||
						MathF.Abs( (q.Inverse * bone.LocalTransform.Rotation).w ) <= .99999f) )
						throw new Exception( $"{clip.Name} lower mask {bone.Name} {i}" );
					++checks;
					previous = q;
				}
				var offset = start.Position - bone.LocalTransform.Position;
				if ( standing && bone.Name == "pelvis" )
				{
					if ( action != "safe" )
						Check( MathF.Abs( offset.z + Stance( kind, action == "aim" ).drop ) < .01f &&
							(start.Position - end.Position).Length < .01f, $"{clip.Name} hip_position" );
					else
						Check( MathF.Abs( offset.z ) < 1.5f && (start.Position - end.Position).Length < .01f, $"{clip.Name} safe hip_position" );
				}
				else if ( standing && bone.Name is "foot_L_IK_target" or "foot_R_IK_target" )
					Check( MathF.Abs( start.Position.z - 3.543f ) < .001f && (start.Position - end.Position).Length < .001f,
						$"{clip.Name} planted target {bone.Name}" );
				else if ( standing && bone.Name is "leg_lower_L" or "leg_lower_R" or "ankle_L" or "ankle_R" )
					Check( offset.Length < .32f && offset.WithX( 0 ).Length < .001f &&
						(start.Position - end.Position).Length < .001f, $"{clip.Name} leg fit {bone.Name}" );
				else
					Check( offset.Length < .01f, $"{clip.Name} scale {bone.Name}" );
				if ( bindLeg )
					Check( MathF.Abs( (start.Rotation.Inverse * bone.LocalTransform.Rotation).w ) > .99999f, $"{clip.Name} lower mask {bone.Name}" );
				if ( action is "idle" or "aim" or "safe" or "walk" or "run" or "safe_walk" or "safe_run" or "crouch_walk" or "safe_crouch_walk" or "idle_upper" or "aim_upper" or "safe_upper" )
					Check( MathF.Abs( (start.Rotation.Inverse * end.Rotation).w ) > .9999f, $"{clip.Name} loop {bone.Name}" );
			}
			++clips;
		}
	}
	// Exercise the imported FBX curves, including the duplicate closing key.
	// An upper take must not leak pelvis motion. Ground strokes must have
	// constant support velocity in the same phase in all six blend samples.
	int groundClips = 0;
	float minLoopDot = 1, minStepDot = 1;
	foreach ( string kind in classes.Where( Blaster ) )
	{
		var directions = new (string suffix, float x, float y)[] {
			("fwd", 1, 0), ("left1", .5f, .8660254f), ("left2", -.5f, .8660254f),
			("bwd", -1, 0), ("right2", -.5f, -.8660254f), ("right1", .5f, -.8660254f)
		};
		var takes = new List<(string name, int frames, Vector3 travel)>();
		foreach ( var (gait, frames, distance) in new[] { ("walk", 32, 60f), ("run", 24, 68f), ("crouch", 28, 46f) } )
			foreach ( var (suffix, x, y) in directions )
				takes.Add( (gait + "_" + suffix, frames, new Vector3( x, y, 0 ) * distance) );
		takes.Add( ("sprint", 32, Vector3.Forward * 72) );
		takes.Add( ("crouch_idle", 30, default) );
		takes.Add( ("turn_left", 24, default) );
		takes.Add( ("turn_right", 24, default) );
		foreach ( var name in new[] { "safe_move", "tuck", "ads", "ready", "fire", "aim_fire" } )
		{
			if ( name == "ready" && kind != "rifle" || kind == "heavy_hip" && name.EndsWith( "fire" ) ) continue;
			takes.Add( (name + "_upper", name.EndsWith( "fire" ) ? 0 : 32, default) );
		}
		foreach ( var (name, frames, travel) in takes )
		{
			cancellationToken.ThrowIfCancellationRequested();
			var filename = folder + "bf2_" + kind + "_" + name + ".anim";
			var clip = Sandbox.Animation.Clip.Load( filename );
			Check( !clip.IsError && clip.SkeletonName == skeleton && MathF.Abs( clip.FrameRate - 30 ) < .001f &&
				clip.FrameCount > 2 && (frames == 0 || clip.FrameCount == frames + 1), filename );
			bool upper = name.EndsWith( "_upper" );
			foreach ( var bone in clip.Skeleton.Bones )
			{
				var start = clip.GetLocalTransform( 0, bone.Index );
				var previous = start;
				bool foot = bone.Name is "foot_L_IK_target" or "foot_R_IK_target";
				bool fitted = bone.Name is "leg_lower_L" or "leg_lower_R" or "ankle_L" or "ankle_R";
				for ( int i = 0; i < clip.FrameCount; ++i )
				{
					var pose = clip.GetLocalTransform( i / (clip.FrameCount - 1f), bone.Index );
					float dot = MathF.Abs( (previous.Rotation.Inverse * pose.Rotation).w );
					minStepDot = Math.Min( minStepDot, dot );
					if ( !(dot > .9238f) ) throw new Exception( $"{filename} discontinuity {bone.Name} {i}: {dot}" );
					if ( i == frames && frames > 0 )
					{
						float loopDot = MathF.Abs( (start.Rotation.Inverse * pose.Rotation).w );
						minLoopDot = Math.Min( minLoopDot, loopDot );
						Check( loopDot > .9999f && (start.Position - pose.Position).Length < .001f, $"{filename} seam {bone.Name}" );
					}
					if ( upper || (!foot && bone.Name != "pelvis") )
					{
						var delta = pose.Position - bone.LocalTransform.Position;
						float allowed = !upper && fitted ? .02f * bone.LocalTransform.Position.Length : .001f;
						if ( delta.Length >= allowed || (pose.Position - start.Position).Length > .001f )
							throw new Exception( $"{filename} bone fit {bone.Name} {i}" );
					}
					if ( foot && !upper )
					{
						int contact = bone.Name == "foot_L_IK_target" ? 0 : frames / 2;
						if ( pose.Position.z < 3.542f ) throw new Exception( $"{filename} sinking {bone.Name} {i}" );
						if ( travel.Length > 0 && i >= contact && i <= contact + frames / 2 )
						{
							var strike = clip.GetLocalTransform( (float)contact / frames, bone.Index );
							var slip = pose.Position - strike.Position + travel * ((i - contact) / (float)frames);
							Check( MathF.Abs( pose.Position.z - 3.543f ) < .001f && slip.Length < .001f,
								$"{filename} support {bone.Name} {i}: {slip}" );
						}
					}
					++checks;
					previous = pose;
				}
			}
			++groundClips;
			++clips;
		}
	}
	Check( groundClips == 134, "ground clip coverage" );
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
	// The boot mesh is rigid below the instep. Measure heel and toe in their respective bone spaces.
	var legs = scene.GetAllComponents<SkinnedModelRenderer>().First( x => x.Model.ResourceName == "l501_legs" ).Model;
	var soles = legs.GetVertices().Select( v => v.Position ).Where( v => v.z < .15f )
		.GroupBy( v => (v.x < 0 ? "ankle_" : "ball_") + (v.y > 0 ? "L" : "R") )
		.ToDictionary( g => g.Key, g => {
			var bind = legs.Bones.AllBones.First( b => b.Name == g.Key ).LocalTransform;
			return g.Select( p => bind.PointToLocal( p ) ).ToArray();
		} );
	Check( soles.Count == 4, "boot mesh" );
	float maxFloorError = 0;
	Transform Bone( string name ) => sm.GetBoneWorldTransform( name );
	void Floor()
	{
		foreach ( var (name, vertices) in soles )
		{
			var bone = Bone( name );
			float z = vertices.Min( p => bone.PointToWorld( p ).z );
			maxFloorError = MathF.Max( maxFloorError, MathF.Abs( z ) );
			Check( MathF.Abs( z ) < .005f, $"{name} sole {z}" );
		}
	}
	void Planted( string kind, bool aim )
	{
		var expected = Stance( kind, aim );
		var l = Bone( "ankle_L" ).Position;
		var r = Bone( "ankle_R" ).Position;
		Check( (l + r).WithZ( 0 ).Length < .05f && (l - r - new Vector3( expected.dx, expected.dy, 0 )).Length < .05f,
			$"{kind} ankle positions {l} {r}" );
		Check( MathF.Abs( Bone( "pelvis" ).Position.z - 36.6141f + expected.drop ) < .4f, $"{kind} pelvis height" );
		Floor();
		foreach ( var side in new[] { "L", "R" } )
		{
			var knee = Bone( "leg_lower_" + side ).Position;
			float bend = Vector3.GetAngle( knee - Bone( "leg_upper_" + side ).Position, Bone( "ankle_" + side ).Position - knee );
			float yaw = Bone( "ball_" + side ).Rotation.Angles().yaw;
			Check( MathF.Abs( bend - (side == "L" ? expected.kneeL : expected.kneeR) ) < 5f, $"{kind} {side} knee {bend}" );
			Check( MathF.Abs( yaw - (side == "L" ? expected.yawL : expected.yawR) ) < .1f, $"{kind} {side} yaw {yaw}" );
		}
	}
	var tested = new HashSet<string>();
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
		string hold = "hold_" + group + "_idle";
		bool bf2 = Blaster( group );
		bool sample = bf2 && tested.Add( group );
		if ( sample )
		{
			for ( int i = 0; i < 91; i++ ) { Step( 1 ); Planted( group, false ); }
			// Verify safety-on ("на предохранителе") full-body standing & upper-body walk/crouch.
			tester.Safe = true;
			Step( 20 );
			Check( Tag( "hold_" + group + "_safe" ) && !Tag( "hold_" + group + "_idle" ), "safe idle" );
			Floor();
			Grip();
			foreach ( var (sp, suffix) in new[] { ("Walk", "safe_walk"), ("Run", "safe_run"), ("Crouch", "safe_upper") } )
			{
				tester.SetPose( sp );
				Step( 20 );
				Check( Tag( "hold_" + group + "_" + suffix ), "safe " + sp );
				Grip();
			}
			tester.Safe = false;
			tester.SetPose( "Idle" );
			Step( 20 );
		}
		Check( body.UseAnimGraph && (unarmed ? !rig.Weapon.IsValid() : Tag( hold ) &&
			rig.Weapon.Enabled && !rig.Weapon.Model.IsError), "idle / mounted model" );
		if ( !unarmed )
		{
			Check( body.TryGetBoneTransformAnimation( "finger_pinky_2_R", out var pinky ) &&
				(pinky.Position - sm.GetBoneWorldTransform( "finger_pinky_2_R" ).Position).Length < .01f,
				"authored little finger" );
		}
		Check( rig.Offhand.IsValid() == entry.Dual, "offhand" );
		Grip();
		foreach ( var pose in new[] { "Walk", "Run", "Crouch", "Idle" } )
		{
			tester.SetPose( pose );
			Step( 20 );
			var locomotion = pose is "Walk" or "Run" ? $"hold_{group}_{pose.ToLowerInvariant()}" : hold;
			if ( bf2 && pose == "Crouch" ) locomotion += "_upper";
			Check( body.UseAnimGraph && (unarmed || Tag( locomotion )), pose );
			Grip();
		}
		tester.Aiming = true;
		Step( 16 );
		if ( !special ) hold = "hold_" + group + "_aim";
		Check( unarmed || Tag( hold ), "ADS" );
		Grip();
		if ( sample )
		{
			for ( int i = 0; i < 91; i++ ) { Step( 1 ); Planted( group, true ); }
			foreach ( bool aim in new[] { false, true } )
			{
				tester.Aiming = aim;
				for ( int i = 0; i < 10; i++ ) { Step( 1 ); Floor(); }
				Planted( group, aim );
			}
			tester.Fire();
			Step( 4 );
			Planted( group, true );
			Grip();
			Step( 15 );
			tester.Reload();
			Step( 12 );
			Check( Tag( "action_" + group + "_reload" ), "standing reload" );
			Planted( group, true );
			Step( 85 );
			foreach ( var pose in new[] { "Walk", "Run", "Crouch" } )
			{
				tester.SetPose( pose );
				Step( 20 );
				Check( Tag( hold + "_upper" ) && !Tag( hold ), pose + " ADS mask" );
				var foot = Bone( "ankle_L" ).Position;
				Step( 6 );
				Check( pose == "Crouch" ? Bone( "pelvis" ).Position.z < 29 : (foot - Bone( "ankle_L" ).Position).Length > 1,
					pose + " ADS legs" );
				Grip();
			}
			tester.SetPose( "Idle" );
			Step( 20 );
			Planted( group, true );
		}
		tester.Jump();
		tester.Fire();
		var tags = new HashSet<string>();
		string action = "action_" + group + (special ? entry.HoldType == "tool" ? "_use" : "_toss" : "_aim_fire");
		for ( int i = 0; i < 42; ++i )
		{
			if ( i == 17 && !special ) tester.Reload();
			Step( 1 );
			foreach ( var stage in new[] { "jump", "rise", "apex", "fall", "land_standing" } )
				if ( Tag( "air_" + stage ) ) tags.Add( stage );
			Check( body.UseAnimGraph && (unarmed || Tag( hold ) || (bf2 && Tag( hold + "_upper" ))), $"lost hold at {i}" );
			if ( bf2 && i == 10 ) Check( Tag( hold + "_upper" ) && !Tag( hold ), "jump ADS mask" );
			if ( i == 3 && !unarmed ) Check( Tag( action ), action );
			bool releases = !string.IsNullOrEmpty( entry.ReleaseTag );
			if ( i == 19 && entry.Support && !special && releases ) Check( rig.SupportWeight is > 0 and < 1, "IK release" );
			if ( i == 25 && !special && !unarmed )
			{
				Check( Tag( "action_" + entry.HoldType + "_reload" ), "airborne reload" );
				if ( releases ) Check( rig.SupportWeight == 0, "reload IK" );
				else Grip();
			}
			if ( i == 18 && entry.HoldType == "throw" ) Check( !rig.Weapon.Enabled, "grenade release" );
		}
		Check( tags.Count == 5, "air stages " + string.Join( ",", tags ) );
		Step( 72 );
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
	// Drive the public graph contract after the wardrobe's own Motion update.
	// Use a controlled run at 185 as well as a sprint at the very same speed.
	int movementCases = 0;
	float worstYaw = 0, worstWrist = 0, worstSlip = 0;
	float Sole( string side )
	{
		float height = float.MaxValue;
		foreach ( string part in new[] { "ankle_", "ball_" } )
		{
			var bone = Bone( part + side );
			foreach ( var vertex in soles[part + side] )
				height = MathF.Min( height, bone.PointToWorld( vertex ).z );
		}
		return height;
	}
	var motion = body.Animation.Parameters;
	void Move( Vector3 velocity, float duck, bool sprint, float turn = 0, bool controlled = true )
	{
		tester.AdvancePreview( dt );
		motion.Set( "move_x", velocity.x );
		motion.Set( "move_y", -velocity.y );
		motion.Set( "move_groundspeed", velocity.Length );
		motion.Set( "combat_intent_speed", velocity.Length );
		motion.Set( "move_rotationspeed", turn );
		motion.Set( "b_sprint_controlled", controlled );
		motion.Set( "b_sprint", sprint );
		motion.Set( "duck", duck );
		sm.Update( dt );
		tester.FinishPose( dt );
	}
	tester.Aiming = false;
	tester.Safe = false;
	tester.SetPose( "Idle" );
	var sides = new[] { "L", "R" };
	foreach ( var id in new[] { Roleplay.CloneWeapon.DC15S, Roleplay.CloneWeapon.DC15A, Roleplay.CloneWeapon.Z6,
		Roleplay.CloneWeapon.DC17, Roleplay.CloneWeapon.DualDC17 } )
	{
		tester.Equip( id );
		var entry = Roleplay.CloneWeaponCatalog.Get( id );
		string tag = "bf2_loco_" + entry.HoldType + "_";
		foreach ( var (mode, speed) in new[] { ("walk", 60), ("run", 185), ("crouch", 40), ("ads", 48),
			("fire", 185), ("ads_fire", 48), ("sprint", 185), ("safe", 60), ("safe_sprint", 185),
			("safe_run", 185), ("safe_crouch", 40), ("crouch_ads", 40), ("crouch_fire", 40), ("left", 0), ("right", 0) } )
		{
			cancellationToken.ThrowIfCancellationRequested();
			bool sprint = mode.EndsWith( "sprint" );
			bool fire = mode.EndsWith( "fire" );
			bool crouch = mode.Contains( "crouch" );
			tester.Aiming = mode.Contains( "ads" );
			tester.Safe = mode.StartsWith( "safe" );
			float turn = mode == "left" ? 75 : mode == "right" ? -75 : 0;
			string gait = speed == 0 ? "turn_" + mode : sprint ? "sprint" : crouch ? "crouch" : speed >= 105 ? "run" : "walk";
			for ( int dir = 0; dir < (speed == 0 || sprint ? 1 : 8); dir++ )
			{
				Vector3 velocity = Rotation.FromYaw( dir * 45 ).Forward * speed;
				var previous = new Vector3[2];
				for ( int frame = -40; frame < 38; ++frame )
				{
					if ( fire && frame % 5 == 0 ) tester.Fire();
					Move( velocity, crouch ? 1 : 0, sprint, turn );
					if ( frame < 0 ) continue;
					Check( Tag( tag + gait ), $"{mode} {dir} gait {gait}" );
					if ( fire && frame == 2 )
						Check( Tag( "action_" + entry.HoldType + (tester.Aiming ? "_aim_fire" : "_fire") ), $"{mode} {dir} action" );
					if ( entry.Support )
					{
						var error = (Bone( "hand_L" ).PointToWorld( Roleplay.CloneWeaponRig.Palm ) - rig.SupportTarget).Length;
						worst = MathF.Max( worst, error );
						Check( rig.SupportWeight == 1 && error < .0001f, $"{mode} support {error}" );
					}
					if ( !sprint && !tester.Safe )
					{
						void Bore( ModelRenderer weapon )
						{
							var angles = (weapon.WorldRotation * entry.ModelRotation.Inverse).Angles();
							worstYaw = Math.Max( worstYaw, Math.Abs( angles.yaw ) );
							Check( Math.Abs( angles.yaw ) < 5 && Math.Abs( angles.pitch ) < 5, $"{mode} bore {angles}" );
						}
						Bore( rig.Weapon );
						if ( entry.Dual ) Bore( rig.Offhand );
					}
					float floor = Math.Abs( Math.Min( Sole( "L" ), Sole( "R" ) ) );
					maxFloorError = Math.Max( maxFloorError, floor );
					Check( floor < .001f, $"{mode} stance floor {floor}" );
					for ( int j = 0; j < sides.Length; j++ )
					{
						string side = sides[j];
						var hand = Bone( "hand_" + side );
						float bend = Vector3.GetAngle( hand.Rotation.Forward, hand.Position - Bone( "arm_lower_" + side ).Position );
						worstWrist = Math.Max( worstWrist, bend );
						Check( bend < 30, $"{mode} {side} wrist {bend}" );
						var ankle = Bone( "ankle_" + side ).Position;
						if ( frame > 0 && speed > 0 && Math.Abs( ankle.z - 3.543f ) < .001f && Math.Abs( previous[j].z - 3.543f ) < .001f )
						{
							float slip = (ankle - previous[j] + velocity * dt).WithZ( 0 ).Length;
							worstSlip = Math.Max( worstSlip, slip );
							Check( slip < .005f, $"{mode} {dir} {side} stance slip {slip}" );
						}
						previous[j] = ankle;
					}
				}
				++movementCases;
			}
			await Task.Yield();
		}
		tester.Aiming = tester.Safe = false;
		for ( int i = 0; i < 32; ++i ) Move( Vector3.Forward * 185, 0, false, controlled: false );
		Check( Tag( tag + "sprint" ), "forward sprint fallback" );
		for ( int i = 0; i < 8; ++i ) { tester.Fire(); Move( Vector3.Forward * 185, 0, true ); }
		Check( Tag( tag + "run" ) && !Tag( tag + "sprint" ), "sprint cancel" );
		for ( int i = 0; i < 30; ++i ) Move( Vector3.Zero, 0, false );
	}
	// Bare Human Citizen (zero clone armor equipped) with BF2 Rifle HoldType on human_clone_combat.ag
	tester.Wardrobe.ClearAll();
	tester.RefreshOutfit();
	tester.Aiming = false;
	tester.Equip( Roleplay.CloneWeapon.DC15S );
	Step( 20 );
	Check( body.Model.ResourceName == "human" && body.UseAnimGraph && Tag( "hold_rifle_idle" ), "bare human citizen rifle" );
	tester.Wardrobe.LoadPreset( "l501_helmet,l501_chest,l501_legs,base_clone_belt".Split( ',' ) );
	tester.RefreshOutfit();
	tester.Equip( Roleplay.CloneWeapon.DC15A );
	tester.Aiming = true;
	Step( 20 );
	foreach ( var (duck, speed, upper) in new[] { (.249f, 11.99f, false), (.25f, 0f, true), (0f, 12f, true), (0f, 0f, false) } )
	{
		body.Animation.Parameters.Set( "duck", duck );
		body.Animation.Parameters.Set( "move_groundspeed", speed );
		for ( int i = 0; i < 10; ++i ) sm.Update( dt );
		Check( Tag( upper ? "hold_heavy_rifle_aim_upper" : "hold_heavy_rifle_aim" ), $"threshold duck={duck} speed={speed}" );
	}
	foreach ( var direction in new[] { "n", "s", "e", "w" } )
	{
		var p = body.Animation.Parameters;
		p.Set( "land_type", direction );
		p.Set( "b_landing", true );
		for ( int i = 0; i < 5; i++ ) sm.Update( dt );
		Check( Tag( "air_land_" + direction ) && Tag( "hold_heavy_rifle_aim_upper" ), "landing " + direction );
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
	presentation.GetType().GetMethod( "GunAction", flags ).Invoke( presentation, new object[] { false } );
	Tick( 3 );
	Check( skin.Animation.IsTagActive( "action_heavy_rifle_fire" ), "player fire" );
	Mode( Roleplay.Locomotion.Airborne );
	Tick( 9 );
	Check( skin.UseAnimGraph && skin.Animation.IsTagActive( "air_apex" ) &&
		skin.Animation.IsTagActive( "hold_heavy_rifle_idle_upper" ), "player airborne hold" );
	Mode( Roleplay.Locomotion.Ladder );
	Tick( 5 );
	Check( !skin.UseAnimGraph && skin.Sequence.Name == "Climb_Idle", "ladder" );
	Mode( Roleplay.Locomotion.Grounded );
	Tick( 25 );
	Check( skin.UseAnimGraph && skin.Animation.IsTagActive( "hold_heavy_rifle_idle" ), "ladder exit" );
	typeof(Roleplay.CharacterMovement).GetProperty( "Life" ).SetValue( pawn, Roleplay.Life.Incapacitated );
	Tick( 3 );
	Check( !skin.UseAnimGraph && skin.Sequence.Name == "Swim_N", "incapacitated" );
	typeof(Roleplay.CharacterMovement).GetProperty( "Life" ).SetValue( pawn, Roleplay.Life.Alive );
	Tick( 25 );
	Check( skin.UseAnimGraph && skin.Animation.IsTagActive( "hold_heavy_rifle_idle" ), "recovery" );
	Check( worst < .0001f && maxFloorError < .001f, "grip / planted floor tolerance" );
	return new { checks, clips, groundClips, movementCases, minLoopDot, minStepDot, worstYaw, worstWrist, worstSlip,
		weapons = Roleplay.CloneWeaponCatalog.All.Count - 1, classes, maxGripError = worst, maxFloorError };
}
finally { scene.Destroy(); }
