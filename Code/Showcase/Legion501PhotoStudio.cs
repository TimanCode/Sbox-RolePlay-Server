using System;
using System.Collections.Generic;
using System.Linq;

namespace CloneWars.Showcase;

/// <summary>
/// Posing &amp; screenshot studio camera for the 501st Legion showcase.
/// Hotkeys in Play mode:
///   1-3   : 3 curated 501st photo compositions (Command Vanguard / Heavy Z-6 Assault / Recon Strike Team)
///   4     : Full 9-man 501st Squad Poster
///   5     : Clean Solo Portrait Lineup Bay
///   P     : Render &amp; save all 3 curated studio photos (1920x1080 PNG) straight from s&amp;box!
///   F     : Toggle free-flight screenshot camera (WASD, Q/E, Mouse, Shift = slow precision, Scroll = FOV)
///   Space : Toggle freeze / subtle alive breathing on all posed clones
///   R     : Reset active preset camera
/// </summary>
public sealed class Legion501PhotoStudio : Component, Component.ExecuteInEditor
{
	readonly record struct Preset( string FileName, string Label, Vector3 Eye, Vector3 Target, float Fov );
	readonly record struct CastMember( string RoleKey, Vector3 Pos, float Yaw, string Stance, float AimYaw, float AimPitch, float HeadYaw );
	readonly record struct PhotoPlan( string FileName, Vector3 Eye, Vector3 Target, float Fov, bool ShowLaat, CastMember[] Cast );

	static readonly Preset[] Presets =
	[
		new( "501st_photo_01_command_vanguard.png", "Photo 1: Command Vanguard",   new( -8,   -206, 44 ), new( 0,    -18, 38 ), 52 ),
		new( "501st_photo_02_heavy_z6_assault.png", "Photo 2: Heavy Z-6 Assault",  new( -628, -196, 42 ), new( -640, -16, 37 ), 50 ),
		new( "501st_photo_03_recon_strike_team.png","Photo 3: Recon Strike Team",  new( 652,  -198, 42 ), new( 640,  -16, 36 ), 50 ),
		new( "501st_photo_04_full_squad_poster.png","Full 9-Man Squad Poster",     new( 0,    340,  66 ), new( 0,    640, 44 ), 54 ),
		new( "501st_photo_05_solo_lineup.png",      "Solo Portrait Lineup",        new( 1380, -230, 52 ), new( 1380,   0, 42 ), 52 ),
	];

	static readonly PhotoPlan[] CapturePlans =
	[
		// Photo 1: Command Vanguard — Captain Rex (Dual DC-17) + ARC Trooper (WESTAR-M5) + 501st Officer (DC-17) + LAAT/i Hangar Backdrop
		new(
			"501st_photo_01_command_vanguard.png",
			new( -6, -206, 44 ), new( 0, -18, 38 ), 52f, true,
			[
				new( "rex",     new( 0,   -34, 0 ), -90f,  "Dual",         -4f, 1f,  6f ),
				new( "arc",     new( 44,   -6, 0 ), -112f, "RifleReady",    8f, 1f, -8f ),
				new( "officer", new( -44,  -6, 0 ), -68f,  "SidearmReady", -6f, 1f,  6f ),
			]
		),
		// Photo 2: Heavy Z-6 Assault Breach — Heavy Trooper (authentic underhand Z-6 IK hold) + Kneeling Trooper (DC-15A) + Medic (DC-15S)
		new(
			"501st_photo_02_heavy_z6_assault.png",
			new( 6, -184, 41 ), new( 0, -18, 37 ), 49f, false,
			[
				new( "heavy",   new( -2,  -30, 0 ), -86f,  "HeavyHip",      6f, -2f, 20f ),
				new( "trooper", new( -48, -14, 0 ), -58f,  "CrouchAim",   -10f,  2f, 12f ),
				new( "medic",   new( 48,   -4, 0 ), -116f, "RifleReady",   10f,  1f, -8f ),
			]
		),
		// Photo 3: Recon & Strike Team — Sniper (DC-15X Overwatch) + ARF Scout (Low Crouch DC-15S) + Clone Pilot (DC-17 Flank)
		new(
			"501st_photo_03_recon_strike_team.png",
			new( 10, -196, 42 ), new( 2, -16, 36 ), 50f, false,
			[
				new( "sniper",  new( -40, -14, 0 ), -58f,  "SniperWatch", -6f, 0f, 14f ),
				new( "arf",     new( 10,  -34, 0 ), -118f, "CrouchAim",   12f, 2f, -10f ),
				new( "pilot",   new( 52,    4, 0 ), -116f, "SidearmReady", 6f, 1f, -8f ),
			]
		),
	];

	[Property] public bool AutoCaptureThreePhotos { get; set; } = false;

	static int _lastCapturedRev;
	const int CaptureRev = 6;

	CameraComponent camera;
	int activePreset;
	bool freeCam;
	bool frozen = true;
	Angles look;

	bool capturing;
	int captureShotIndex;
	int settleFrames;
	Vector3 savedCamPos;
	Rotation savedCamRot;
	float savedCamFov;
	Color savedCamBg;
	readonly List<(GameObject go, Vector3 pos, Rotation rot)> savedTransforms = new();
	readonly List<(Legion501PhotoPose poser, string stance, float aimYaw, float aimPitch, float headYaw)> savedPoses = new();
	readonly List<GameObject> tempLights = new();

	protected override void OnEnabled()
	{
		camera = GetComponent<CameraComponent>();
	}

	protected override void OnStart()
	{
		camera = GetComponent<CameraComponent>();
		ApplyPreset( 0 );
		SyncFreeze();
	}

	protected override void OnUpdate()
	{
		camera ??= GetComponent<CameraComponent>();
		if ( !camera.IsValid() ) return;

		if ( AutoCaptureThreePhotos && !capturing && _lastCapturedRev != CaptureRev )
		{
			_lastCapturedRev = CaptureRev;
			StartCaptureSequence();
		}

		if ( capturing )
		{
			StepCaptureSequence();
			return;
		}

		if ( Game.IsEditor && !Game.IsPlaying ) return;

		if ( Input.Keyboard.Pressed( "1" ) ) ApplyPreset( 0 );
		else if ( Input.Keyboard.Pressed( "2" ) ) ApplyPreset( 1 );
		else if ( Input.Keyboard.Pressed( "3" ) ) ApplyPreset( 2 );
		else if ( Input.Keyboard.Pressed( "4" ) ) ApplyPreset( 3 );
		else if ( Input.Keyboard.Pressed( "5" ) ) ApplyPreset( 4 );
		else if ( Input.Keyboard.Pressed( "R" ) ) ApplyPreset( activePreset );
		else if ( Input.Keyboard.Pressed( "P" ) ) StartCaptureSequence();

		if ( Input.Keyboard.Pressed( "Space" ) )
		{
			frozen = !frozen;
			SyncFreeze();
		}

		if ( Input.Keyboard.Pressed( "F" ) )
		{
			freeCam = !freeCam;
			look = WorldRotation.Angles();
		}

		if ( !freeCam ) return;

		look = (look + Input.AnalogLook).Normal;
		look.pitch = Math.Clamp( look.pitch, -89, 89 );
		look.roll = 0;
		WorldRotation = look.ToRotation();

		float lift = (Input.Keyboard.Down( "E" ) ? 1 : 0) - (Input.Keyboard.Down( "Q" ) ? 1 : 0);
		var motion = WorldRotation * Input.AnalogMove.WithZ( 0 ) + Vector3.Up * lift;
		float speed = Input.Down( "Run" ) ? 55f : 190f;
		WorldPosition += motion.ClampLength( 1 ) * speed * Time.Delta;

		if ( MathF.Abs( Input.MouseWheel.y ) > 0.01f )
			camera.FieldOfView = Math.Clamp( camera.FieldOfView - Input.MouseWheel.y * 3f, 22f, 75f );
	}

	[Button]
	public void CaptureThreePhotos()
	{
		if ( !capturing ) StartCaptureSequence();
	}

	static Legion501PhotoPose FindCloneByRole( List<Legion501PhotoPose> posers, string roleKey )
	{
		// Prefer squad/bay clones over solo lineup clones
		var ordered = posers.OrderBy( p => p.GameObject.Name.StartsWith( "Solo_" ) ? 1 : 0 ).ToList();
		return roleKey switch
		{
			"rex"     => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "Rex", StringComparison.OrdinalIgnoreCase ) ),
			"arc"     => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "ARC", StringComparison.OrdinalIgnoreCase ) ),
			"heavy"   => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "Heavy", StringComparison.OrdinalIgnoreCase ) ),
			"trooper" => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "Trooper", StringComparison.OrdinalIgnoreCase )
				&& !p.GameObject.Name.Contains( "ARC", StringComparison.OrdinalIgnoreCase )
				&& !p.GameObject.Name.Contains( "Heavy", StringComparison.OrdinalIgnoreCase ) ),
			"arf"     => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "ARF", StringComparison.OrdinalIgnoreCase ) ),
			"officer" => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "Officer", StringComparison.OrdinalIgnoreCase ) ),
			"sniper"  => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "Sniper", StringComparison.OrdinalIgnoreCase ) ),
			"medic"   => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "Medic", StringComparison.OrdinalIgnoreCase ) ),
			"pilot"   => ordered.FirstOrDefault( p => p.GameObject.Name.Contains( "Pilot", StringComparison.OrdinalIgnoreCase ) ),
			_         => null,
		};
	}

	void StartCaptureSequence()
	{
		camera ??= GetComponent<CameraComponent>();
		if ( !camera.IsValid() ) return;

		capturing = true;
		captureShotIndex = 0;
		savedCamPos = WorldPosition;
		savedCamRot = WorldRotation;
		savedCamFov = camera.FieldOfView;
		savedCamBg = camera.BackgroundColor;
		savedTransforms.Clear();
		savedPoses.Clear();
		ClearTempLights();

		var posers = Scene.GetAllComponents<Legion501PhotoPose>().ToList();
		Log.Info( $"[501st Photo Studio] Starting 3-photo capture with {posers.Count} clones: {string.Join( ", ", posers.Select( p => p.GameObject.Name ) )}" );

		foreach ( var poser in posers )
		{
			poser.EnsureArmorVisible();
			savedTransforms.Add( (poser.GameObject, poser.WorldPosition, poser.WorldRotation) );
			savedPoses.Add( (poser, poser.Stance, poser.AimYaw, poser.AimPitch, poser.HeadYaw) );
		}
		foreach ( var go in Scene.GetAllObjects( true ) )
		{
			if ( go.Name.Contains( "LAAT", StringComparison.OrdinalIgnoreCase )
				|| go.Name.Contains( "BackWall", StringComparison.OrdinalIgnoreCase ) )
				savedTransforms.Add( (go, go.WorldPosition, go.WorldRotation) );
		}

		SpawnStudioLights( Vector3.Zero );
		camera.BackgroundColor = new Color( 0.045f, 0.068f, 0.11f, 1f );
		FileSystem.Data.CreateDirectory( "legion501_photos" );

		StageShot( 0 );
	}

	void StageShot( int idx )
	{
		var plan = CapturePlans[idx];
		var posers = Scene.GetAllComponents<Legion501PhotoPose>().ToList();

		// Park unused clones cleanly out of frame (never disable GameObject so AnimGraph stays live)
		int parkSlot = 0;
		foreach ( var p in posers )
		{
			p.ClearBoneOverrides();
			p.WorldPosition = new Vector3( 2200f + parkSlot * 60f, 900f, 0f );
			parkSlot++;
		}

		// Position LAAT/i backdrop cleanly behind Photo 1 (push BackWall further back so LAAT/i is unobstructed!)
		foreach ( var go in Scene.GetAllObjects( true ) )
		{
			if ( go.Name.Contains( "LAAT", StringComparison.OrdinalIgnoreCase ) )
			{
				go.WorldPosition = plan.ShowLaat ? new Vector3( 115f, 340f, 0f ) : new Vector3( 2600f, 1400f, 0f );
				go.WorldRotation = Rotation.FromYaw( -140f );
			}
			else if ( go.Name.Contains( "BackWall", StringComparison.OrdinalIgnoreCase ) )
			{
				go.WorldPosition = plan.ShowLaat ? new Vector3( 0f, 760f, 130f ) : new Vector3( 0f, 230f, 130f );
			}
		}

		// Stage the 3 curated 501st clones for this photo
		foreach ( var c in plan.Cast )
		{
			var poser = FindCloneByRole( posers, c.RoleKey );
			if ( !poser.IsValid() )
			{
				Log.Warning( $"[501st Photo Studio] Could not find clone for role '{c.RoleKey}'!" );
				continue;
			}
			poser.ClearBoneOverrides();
			poser.WorldPosition = c.Pos;
			poser.WorldRotation = Rotation.FromYaw( c.Yaw );
			poser.Stance = c.Stance;
			poser.AimYaw = c.AimYaw;
			poser.AimPitch = c.AimPitch;
			poser.HeadYaw = c.HeadYaw;
			poser.EnsureArmorVisible();
			poser.ApplyPoseNow();
		}

		WorldPosition = plan.Eye;
		WorldRotation = Rotation.LookAt( plan.Target - plan.Eye, Vector3.Up );
		camera.FieldOfView = plan.Fov;

		// Let s&box tick 14 real engine frames so AnimGraph transitions completely and Borealis skins cleanly
		settleFrames = 14;
	}

	void StepCaptureSequence()
	{
		if ( settleFrames > 0 )
		{
			settleFrames--;
			return;
		}

		var plan = CapturePlans[captureShotIndex];
		WorldPosition = plan.Eye;
		WorldRotation = Rotation.LookAt( plan.Target - plan.Eye, Vector3.Up );
		camera.FieldOfView = plan.Fov;

		foreach ( var poser in Scene.GetAllComponents<Legion501PhotoPose>() )
			if ( poser.WorldPosition.x < 1000f )
				poser.RefreshPoseImmediate();

		using var bmp = new Bitmap( 1920, 1080 );
		camera.RenderToBitmap( bmp, false );
		var png = bmp.ToPng();
		string rel = $"legion501_photos/{plan.FileName}";
		FileSystem.Data.WriteAllBytes( rel, png );
		Log.Info( $"[501st Photo Studio] Saved {FileSystem.Data.GetFullPath( rel )} ({png.Length / 1024} KB)" );

		captureShotIndex++;
		if ( captureShotIndex < CapturePlans.Length )
		{
			StageShot( captureShotIndex );
		}
		else
		{
			FinishCaptureSequence();
		}
	}

	void FinishCaptureSequence()
	{
		ClearTempLights();
		foreach ( var (go, pos, rot) in savedTransforms )
		{
			if ( !go.IsValid() ) continue;
			go.WorldPosition = pos;
			go.WorldRotation = rot;
		}
		foreach ( var (poser, stance, aimYaw, aimPitch, headYaw) in savedPoses )
		{
			if ( !poser.IsValid() ) continue;
			poser.ClearBoneOverrides();
			poser.Stance = stance;
			poser.AimYaw = aimYaw;
			poser.AimPitch = aimPitch;
			poser.HeadYaw = headYaw;
			poser.ApplyPoseNow();
		}

		WorldPosition = savedCamPos;
		WorldRotation = savedCamRot;
		camera.FieldOfView = savedCamFov;
		camera.BackgroundColor = savedCamBg;
		capturing = false;
		Log.Info( "[501st Photo Studio] All 3 1920x1080 studio photos completed and scene restored!" );
	}

	void SpawnStudioLights( Vector3 center )
	{
		var amb = new GameObject( true, "_TempPhotoAmbient" );
		amb.Components.Create<AmbientLight>().Color = new Color( 0.24f, 0.30f, 0.40f, 1f );
		tempLights.Add( amb );

		// Overhead softbox so the hangar deck & armor highlights read crisply
		var overhead = new GameObject( true, "_TempPhotoOverhead" );
		overhead.WorldPosition = center + new Vector3( 0, -45, 195 );
		var ohPt = overhead.Components.Create<PointLight>();
		ohPt.LightColor = new Color( 0.85f, 0.90f, 1.0f, 1f );
		ohPt.Radius = 640f;
		ohPt.Shadows = false;
		tempLights.Add( overhead );

		// Warm-neutral hero key light (3/4 camera-left high)
		var key = new GameObject( true, "_TempPhotoKey" );
		key.WorldPosition = center + new Vector3( -135, -185, 148 );
		key.WorldRotation = Rotation.LookAt( (center + new Vector3( 0, -14, 38 )) - key.WorldPosition, Vector3.Up );
		var keySpot = key.Components.Create<SpotLight>();
		keySpot.LightColor = new Color( 1.55f, 1.48f, 1.40f, 1f );
		keySpot.Radius = 780f;
		keySpot.ConeOuter = 70f;
		keySpot.ConeInner = 36f;
		keySpot.Shadows = true;
		tempLights.Add( key );

		// Cool fill light (camera-right low-mid)
		var fill = new GameObject( true, "_TempPhotoFill" );
		fill.WorldPosition = center + new Vector3( 130, -160, 74 );
		fill.WorldRotation = Rotation.LookAt( (center + new Vector3( 0, -14, 38 )) - fill.WorldPosition, Vector3.Up );
		var fillSpot = fill.Components.Create<SpotLight>();
		fillSpot.LightColor = new Color( 0.65f, 0.80f, 1.05f, 1f );
		fillSpot.Radius = 680f;
		fillSpot.ConeOuter = 74f;
		fillSpot.ConeInner = 40f;
		fillSpot.Shadows = false;
		tempLights.Add( fill );

		// Crisp 501st Legion cobalt rim lights (left & right behind squad)
		var rimR = new GameObject( true, "_TempPhotoRimR" );
		rimR.WorldPosition = center + new Vector3( 145, 115, 118 );
		rimR.WorldRotation = Rotation.LookAt( (center + new Vector3( 0, -14, 44 )) - rimR.WorldPosition, Vector3.Up );
		var rimRSpot = rimR.Components.Create<SpotLight>();
		rimRSpot.LightColor = new Color( 0.35f, 0.78f, 1.75f, 1f );
		rimRSpot.Radius = 680f;
		rimRSpot.ConeOuter = 68f;
		rimRSpot.ConeInner = 32f;
		rimRSpot.Shadows = false;
		tempLights.Add( rimR );

		var rimL = new GameObject( true, "_TempPhotoRimL" );
		rimL.WorldPosition = center + new Vector3( -145, 115, 116 );
		rimL.WorldRotation = Rotation.LookAt( (center + new Vector3( 0, -14, 44 )) - rimL.WorldPosition, Vector3.Up );
		var rimLSpot = rimL.Components.Create<SpotLight>();
		rimLSpot.LightColor = new Color( 0.48f, 0.84f, 1.55f, 1f );
		rimLSpot.Radius = 680f;
		rimLSpot.ConeOuter = 68f;
		rimLSpot.ConeInner = 32f;
		rimLSpot.Shadows = false;
		tempLights.Add( rimL );

		// Sleek Venator hangar backdrop wash illuminating the back wall, pillars, and LAAT/i hull
		var wallWash = new GameObject( true, "_TempPhotoWallWash" );
		wallWash.WorldPosition = center + new Vector3( 0, 120, 125 );
		wallWash.WorldRotation = Rotation.LookAt( (center + new Vector3( 0, 260, 75 )) - wallWash.WorldPosition, Vector3.Up );
		var washSpot = wallWash.Components.Create<SpotLight>();
		washSpot.LightColor = new Color( 0.45f, 0.88f, 1.65f, 1f );
		washSpot.Radius = 900f;
		washSpot.ConeOuter = 86f;
		washSpot.ConeInner = 44f;
		washSpot.Shadows = false;
		tempLights.Add( wallWash );
	}

	void ClearTempLights()
	{
		foreach ( var l in tempLights )
			if ( l.IsValid() ) l.Destroy();
		tempLights.Clear();
	}

	void ApplyPreset( int index )
	{
		activePreset = Math.Clamp( index, 0, Presets.Length - 1 );
		freeCam = false;
		var p = Presets[activePreset];
		WorldPosition = p.Eye;
		WorldRotation = Rotation.LookAt( p.Target - p.Eye, Vector3.Up );
		if ( camera.IsValid() ) camera.FieldOfView = p.Fov;
	}

	void SyncFreeze()
	{
		foreach ( var poser in Scene.GetAllComponents<Legion501PhotoPose>() )
			poser.Frozen = frozen;
	}
}

/// <summary>
/// Live Editor + Play combat poser for 501st Legion models using the native s&amp;box humanoid animgraph,
/// PLUS exact 2-bone analytic Arm IK (reading clean pre-override animation transforms!) for the iconic
/// Z-6 Rotary Cannon underhand carry-handle grip and Captain Rex's dual DC-17 heroic aim!
/// </summary>
public sealed class Legion501PhotoPose : Component, Component.ExecuteInEditor
{
	[Property] public string Stance { get; set; } = "RifleReady";
	[Property] public Vector3 Grip { get; set; }
	[Property] public Vector3 OffGrip { get; set; }
	[Property] public bool Sideways { get; set; } = true;
	[Property] public float AimYaw { get; set; }
	[Property] public float AimPitch { get; set; }
	[Property] public float HeadYaw { get; set; }
	[Property] public float WeaponPitch { get; set; }
	[Property] public float Phase { get; set; }
	[Property] public bool Frozen { get; set; } = true;

	SkinnedModelRenderer body;
	GameObject rightWeapon, leftWeapon;
	float elapsed;

	// Exact Z-6 attachment local offsets from z6_rotary_blaster.vmdl (+X is barrel forward)
	static readonly Vector3 Z6GripR = new( -19.685f, 0f, -0.787f );
	static readonly Vector3 Z6GripL = new( -8.661f, 0f, 6.142f );

	protected override void OnEnabled()
	{
		body = GetComponent<SkinnedModelRenderer>();
		rightWeapon = GameObject.Children.FirstOrDefault( c => c.Name == "Weapon_R" );
		leftWeapon = GameObject.Children.FirstOrDefault( c => c.Name == "Weapon_L" );
		if ( !body.IsValid() ) return;

		EnsureArmorVisible();
		body.Animation.Graph = Sandbox.Animation.Graph.Load( "models/citizen_human/animgraphs/human.ag" );
		ApplyPoseParameters( 0f );
	}

	public void EnsureArmorVisible()
	{
		body ??= GetComponent<SkinnedModelRenderer>();
		if ( !body.IsValid() ) return;
		body.PlayAnimationsInEditorScene = true;
		foreach ( var skin in GameObject.GetComponentsInChildren<SkinnedModelRenderer>( true ) )
		{
			skin.PlayAnimationsInEditorScene = true;
			if ( skin != body )
			{
				skin.BoneMergeTarget = body;
				skin.DeformationMode = SkinnedModelRenderer.DeformationModeType.None;
			}
		}
	}

	public void ClearBoneOverrides()
	{
		body ??= GetComponent<SkinnedModelRenderer>();
		if ( body.IsValid() )
			body.SceneModel?.ClearBoneOverrides();
	}

	public void ApplyPoseNow()
	{
		body ??= GetComponent<SkinnedModelRenderer>();
		if ( !body.IsValid() ) return;
		ApplyPoseParameters( 0f );
	}

	protected override void OnUpdate()
	{
		if ( !body.IsValid() ) return;
		if ( !Frozen ) elapsed += Time.Delta;
		float wave = Frozen ? 0f : MathF.Sin( Phase * 6.28318f + elapsed * 1.15f );
		ApplyPoseParameters( wave );
	}

	void ApplyPoseParameters( float wave )
	{
		var parameters = body.Animation.Parameters;
		bool dual = Stance == "Dual";
		bool pistol = dual || Stance == "SidearmReady";
		bool idle = Stance == "HeroIdle" || Stance == "HeavyHip";

		string holdType = idle ? "none" : (pistol ? "pistol" : "rifle");
		int handedness = (dual || Stance == "SidearmReady") ? 1 : 0;
		float duck = Stance switch
		{
			"CrouchAim" => 1.0f,
			"SniperWatch" => 0.35f,
			"HeavyHip" => 0.16f,
			_ => 0.0f
		};

		parameters.TrySet( "b_grounded", true );
		parameters.TrySet( "holdtype", holdType );
		parameters.TrySet( "holdtype_handedness", handedness );
		parameters.TrySet( "duck", duck );
		parameters.TrySet( "move_x", 0f );
		parameters.TrySet( "wish_x", 0f );
		parameters.TrySet( "move_groundspeed", 0f );
		parameters.TrySet( "wish_groundspeed", 0f );

		float yawRad = (AimYaw + wave * 2.5f) * (MathF.PI / 180f);
		float headRad = (AimYaw + HeadYaw + wave * 3.0f) * (MathF.PI / 180f);
		float pitchVal = AimPitch + wave * 1.2f;

		var bodyAim = new Vector3( MathF.Cos( yawRad ) * 100f, MathF.Sin( yawRad ) * 100f, pitchVal * 1.8f );
		var headAim = new Vector3( MathF.Cos( headRad ) * 100f, MathF.Sin( headRad ) * 100f, pitchVal * 1.6f );

		parameters.TrySet( "aim_body", bodyAim );
		parameters.TrySet( "aim_head", headAim );
		parameters.TrySet( "aim_eyes", headAim );
		parameters.TrySet( "aim_body_pitch", pitchVal );
	}

	public void RefreshPoseImmediate()
	{
		body ??= GetComponent<SkinnedModelRenderer>();
		rightWeapon ??= GameObject.Children.FirstOrDefault( c => c.Name == "Weapon_R" );
		leftWeapon ??= GameObject.Children.FirstOrDefault( c => c.Name == "Weapon_L" );
		if ( !body.IsValid() ) return;

		ApplyPoseParameters( 0f );
		PlantFeet();
		ApplyWeaponAndIK();
	}

	protected override void OnPreRender()
	{
		if ( !body.IsValid() ) return;
		PlantFeet();
		ApplyWeaponAndIK();
	}

	void ApplyWeaponAndIK()
	{
		if ( Stance == "HeavyHip" )
		{
			PoseHeavyZ6();
			return;
		}

		if ( Stance == "Dual" && leftWeapon.IsValid() )
		{
			// Bring Captain Rex's left arm cleanly up into a heroic dual-pistol ready aim (using clean animation bones!)
			var targetLeft = WorldTransform.PointToWorld( new Vector3( 19.5f, 11.0f, 51.5f ) );
			var poleLeft = WorldTransform.PointToWorld( new Vector3( 2f, 25f, 41f ) );
			SolveArmIK( "arm_upper_L", "arm_lower_L", "hand_L", targetLeft, poleLeft );
			var aimRot = WorldRotation * Rotation.From( new Angles( -3f, 14f, 0f ) );
			PlaceWeapon( leftWeapon, targetLeft + aimRot * new Vector3( 2.8f, 0.2f, -0.5f ), aimRot, OffGrip != Vector3.Zero ? OffGrip : Grip );
		}

		if ( rightWeapon.IsValid() && body.TryGetBoneTransform( "hold_R", out var main ) )
			PlaceWeapon( rightWeapon, main.Position, main.Rotation, Grip );

		if ( Stance != "Dual" && leftWeapon.IsValid() && body.TryGetBoneTransform( "hold_L", out var off ) )
			PlaceWeapon( leftWeapon, off.Position, off.Rotation, OffGrip != Vector3.Zero ? OffGrip : Grip );
	}

	/// <summary>
	/// Iconic low hip-slung Z-6 Rotary Cannon underhand carry-handle hold (matching user's reference art):
	/// - Right hand dropped low at right hip gripping the rear lower trigger grip (grip_R)
	/// - Left hand reaching across over the top of the receiver gripping the top chainsaw carry handle (grip_L)
	/// - Rotary barrels angled diagonally forward-left across the waist, tilted slightly upward.
	/// </summary>
	void PoseHeavyZ6()
	{
		if ( !rightWeapon.IsValid() ) return;

		// Z-6 barrels run along +X in model space; sweep diagonally across waist toward front-left (+Y)
		var z6LocalRot = Rotation.From( new Angles( -7f + WeaponPitch, 48f, 0f ) );
		var z6WorldRot = WorldRotation * z6LocalRot;

		// Anchor rear trigger grip (grip_R) cleanly at the right hip/waist
		var targetGripR = WorldTransform.PointToWorld( new Vector3( 5.5f, -9.2f, 38.5f ) );
		var z6WorldPos = targetGripR - z6WorldRot * Z6GripR;

		rightWeapon.WorldPosition = z6WorldPos;
		rightWeapon.WorldRotation = z6WorldRot;

		// Exact world position of top chainsaw carry handle (grip_L)
		var targetGripL = z6WorldPos + z6WorldRot * Z6GripL;

		// Solve 2-bone analytic IK on BOTH arms onto grip_R (right hip) & grip_L (top carry handle)
		var poleR = WorldTransform.PointToWorld( new Vector3( -10f, -24f, 40f ) );
		var poleL = WorldTransform.PointToWorld( new Vector3( -2f, 26f, 48f ) );

		SolveArmIK( "arm_upper_R", "arm_lower_R", "hand_R", targetGripR, poleR );
		SolveArmIK( "arm_upper_L", "arm_lower_L", "hand_L", targetGripL, poleL );
	}

	void SolveArmIK( string upperName, string lowerName, string handName, Vector3 targetPos, Vector3 poleWorld )
	{
		var bones = body.Model?.Bones;
		if ( bones is null ) return;

		var bUp = bones.GetBone( upperName );
		var bLo = bones.GetBone( lowerName );
		var bHd = bones.GetBone( handName );
		if ( bUp is null || bLo is null || bHd is null ) return;

		// CRITICAL: Always read pre-override ANIMATION bone transforms so previous frames never feed back!
		if ( !body.TryGetBoneTransformAnimation( bUp.NameToken, out var tUp ) ||
			 !body.TryGetBoneTransformAnimation( bLo.NameToken, out var tLo ) ||
			 !body.TryGetBoneTransformAnimation( bHd.NameToken, out var tHd ) )
			return;

		var handChildren = new List<(BoneCollection.Bone bone, Transform rel)>();
		var upTwists = new List<(BoneCollection.Bone bone, Transform rel)>();
		var loTwists = new List<(BoneCollection.Bone bone, Transform rel)>();

		foreach ( var b in bones.AllBones )
		{
			if ( b == bUp || b == bLo || b == bHd ) continue;
			if ( IsDescendantOf( b, bHd ) )
			{
				if ( body.TryGetBoneTransformAnimation( b.NameToken, out var ct ) )
					handChildren.Add( (b, tHd.ToLocal( ct )) );
			}
			else if ( b.Parent == bLo && b.Name.Contains( "twist", StringComparison.OrdinalIgnoreCase ) )
			{
				if ( body.TryGetBoneTransformAnimation( b.NameToken, out var ct ) )
					loTwists.Add( (b, tLo.ToLocal( ct )) );
			}
			else if ( b.Parent == bUp && b.Name.Contains( "twist", StringComparison.OrdinalIgnoreCase ) )
			{
				if ( body.TryGetBoneTransformAnimation( b.NameToken, out var ct ) )
					upTwists.Add( (b, tUp.ToLocal( ct )) );
			}
		}

		float l1 = (tLo.Position - tUp.Position).Length;
		float l2 = (tHd.Position - tLo.Position).Length;
		if ( l1 < 0.5f || l2 < 0.5f ) return;

		var toTarget = targetPos - tUp.Position;
		float rawDist = toTarget.Length;
		if ( rawDist < 0.1f ) return;

		float d = Math.Clamp( rawDist, MathF.Abs( l1 - l2 ) + 0.25f, l1 + l2 - 0.12f );
		var fwd = toTarget / rawDist;

		var poleVec = poleWorld - tUp.Position;
		var bend = poleVec - fwd * Vector3.Dot( poleVec, fwd );
		if ( bend.LengthSquared < 1e-4f ) bend = Vector3.Up;
		else bend = bend.Normal;

		float cosA = Math.Clamp( (l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f );
		float sinA = MathF.Sqrt( MathF.Max( 0f, 1f - cosA * cosA ) );

		var elbowPos = tUp.Position + fwd * (l1 * cosA) + bend * (l1 * sinA);
		var wristPos = tUp.Position + fwd * d;

		var oldDir1 = (tLo.Position - tUp.Position).Normal;
		var newDir1 = (elbowPos - tUp.Position).Normal;
		var dR1 = FromTo( oldDir1, newDir1 );

		var tUpNew = new Transform( tUp.Position, dR1 * tUp.Rotation, tUp.Scale );
		var midDir2 = (dR1 * (tHd.Position - tLo.Position)).Normal;
		var newDir2 = (wristPos - elbowPos).Normal;
		var dR2 = FromTo( midDir2, newDir2 );

		var tLoNew = new Transform( elbowPos, dR2 * dR1 * tLo.Rotation, tLo.Scale );
		var tHdNew = new Transform( wristPos, dR2 * dR1 * tHd.Rotation, tHd.Scale );

		body.SetBoneTransform( bUp.NameToken, tUpNew );
		body.SetBoneTransform( bLo.NameToken, tLoNew );
		body.SetBoneTransform( bHd.NameToken, tHdNew );

		foreach ( var (cb, rel) in upTwists ) body.SetBoneTransform( cb.NameToken, tUpNew.ToWorld( rel ) );
		foreach ( var (cb, rel) in loTwists ) body.SetBoneTransform( cb.NameToken, tLoNew.ToWorld( rel ) );
		foreach ( var (cb, rel) in handChildren ) body.SetBoneTransform( cb.NameToken, tHdNew.ToWorld( rel ) );
	}

	static bool IsDescendantOf( BoneCollection.Bone bone, BoneCollection.Bone ancestor )
	{
		var cur = bone.Parent;
		int guard = 0;
		while ( cur is not null && guard++ < 16 )
		{
			if ( cur == ancestor ) return true;
			cur = cur.Parent;
		}
		return false;
	}

	static Rotation FromTo( Vector3 from, Vector3 to )
	{
		float dot = Math.Clamp( Vector3.Dot( from, to ), -1f, 1f );
		if ( dot > 0.9999f ) return Rotation.Identity;
		var axis = Vector3.Cross( from, to );
		if ( axis.LengthSquared < 1e-6f )
			axis = MathF.Abs( from.z ) < 0.9f ? Vector3.Cross( from, Vector3.Up ) : Vector3.Cross( from, Vector3.Forward );
		float angleDeg = MathF.Acos( dot ) * (180f / MathF.PI);
		return Rotation.FromAxis( axis.Normal, angleDeg );
	}

	void PlantFeet()
	{
		float floor = MathF.Min(
			MathF.Min( Sole( "ankle_L", -3.8f, 9f ), Sole( "ankle_R", -3.8f, -9f ) ),
			MathF.Min( Sole( "ball_L", 6f, 9f ), Sole( "ball_R", 6f, -9f ) )
		);
		if ( floor < 50f && MathF.Abs( floor ) < 6f )
			LocalPosition = LocalPosition.WithZ( LocalPosition.z - floor );
	}

	float Sole( string joint, float x, float y )
	{
		if ( !body.TryGetBoneTransformAnimation( joint, out var current ) ) return float.MaxValue;
		var rest = body.Model.GetBoneTransform( joint );
		var sample = rest.PointToLocal( new Vector3( x, y, 0f ) );
		return current.PointToWorld( sample ).z - WorldPosition.z + LocalPosition.z;
	}

	void PlaceWeapon( GameObject weapon, Vector3 position, Rotation aim, Vector3 gripOffset )
	{
		var rot = aim;
		if ( MathF.Abs( WeaponPitch ) > 0.01f )
			rot *= Rotation.FromPitch( WeaponPitch );
		if ( Sideways )
			rot *= Rotation.FromYaw( -90f );
		weapon.WorldPosition = position - aim * gripOffset;
		weapon.WorldRotation = rot;
	}
}
