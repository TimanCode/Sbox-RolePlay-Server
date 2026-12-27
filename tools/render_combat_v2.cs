// Run with sbox-cli run_csharp. Render in disposable scenes, never the active editor scene.
var folder = System.IO.Path.GetFullPath( System.IO.Path.Combine( Project.Current.RootDirectory.FullName, "../workbench/out/combat_v2_frames" ) );
System.IO.Directory.CreateDirectory( folder );
var shots = new (string id, Roleplay.CloneWeapon weapon, string focus, int yaw, int pitch, float width, int frames)[]
{
    ("01_Rifle", Roleplay.CloneWeapon.DC15A, "R", -48, -12, 11, 0),
    ("02_Carbine", Roleplay.CloneWeapon.DC15S, "R", -48, -12, 11, 0),
    ("03_Pistol", Roleplay.CloneWeapon.DC17, "R", -48, -12, 11, 0),
    ("04_Heavy", Roleplay.CloneWeapon.Z6, "R", 78, -14, 10, 0),
    ("05_Rifle", Roleplay.CloneWeapon.DC15A, "L", -48, -17, 12, 0),
    ("06_Carbine", Roleplay.CloneWeapon.DC15S, "L", -48, -17, 12, 0),
    ("07_Handle", Roleplay.CloneWeapon.Z6, "L", 36, 24, 13, 0),
    ("08_DC15S", Roleplay.CloneWeapon.DC15S, "Full", -63, 8, 51, 0),
    ("09_Rifle", Roleplay.CloneWeapon.DC15A, "ADS", 0, 0, 32, 0),
    ("10_Rifle", Roleplay.CloneWeapon.DC15A, "ADS", -90, 0, 39, 0),
    ("11_Rifle", Roleplay.CloneWeapon.DC15A, "ADS", 35, 10, 40, 0),
    ("12_Pistol", Roleplay.CloneWeapon.DC17, "ADS", -21, 5, 37, 0),
    ("13_Carbine", Roleplay.CloneWeapon.DC15S, "ADS", 0, 0, 32, 0),
    ("14_Carbine", Roleplay.CloneWeapon.DC15S, "ADS", -90, 0, 42, 0),
    ("15_Carbine", Roleplay.CloneWeapon.DC15S, "ADS", 35, 10, 40, 0),
    ("16_Dual", Roleplay.CloneWeapon.DualDC17, "ADS", -14, 6, 42, 0),
    ("17_Walk", Roleplay.CloneWeapon.DC15A, "Walk", -32, 4, 79, 1),
    ("18_Walk", Roleplay.CloneWeapon.DC15A, "Walk", -32, 4, 79, 7),
    ("19_Walk", Roleplay.CloneWeapon.DC15A, "Walk", -32, 4, 79, 13),
    ("20_Bandage", Roleplay.CloneWeapon.BactaBandage, "Tool", -48, 28, 16, 0),
    ("21_Run", Roleplay.CloneWeapon.DC15A, "Run", -32, 4, 79, 1),
    ("22_Run", Roleplay.CloneWeapon.DC15A, "Run", -32, 4, 79, 8),
    ("23_Run", Roleplay.CloneWeapon.DC15A, "Run", -32, 4, 79, 15),
    ("24_Spray", Roleplay.CloneWeapon.BactaSpray, "Tool", -65, 16, 12, 0),
    ("25_Lower", Roleplay.CloneWeapon.Z6, "Load", 41, 5, 80, 24),
    ("26_Plant", Roleplay.CloneWeapon.Z6, "Load", 41, 5, 80, 42),
    ("27_Swap", Roleplay.CloneWeapon.Z6, "Load", 61, 8, 77, 82),
    ("28_Heave", Roleplay.CloneWeapon.Z6, "Load", 41, 5, 80, 115),
    ("29_Bandage", Roleplay.CloneWeapon.BactaBandage, "Tool", -55, -28, 16, 0),
    ("30_Spray", Roleplay.CloneWeapon.BactaSpray, "Tool", -138, 25, 12, 0),
    ("31_Cell", Roleplay.CloneWeapon.Z6, "Load", 78, 4, 78, 57),
    ("32_Lift", Roleplay.CloneWeapon.Z6, "Load", 66, 4, 78, 129),
    ("33_Idle", Roleplay.CloneWeapon.None, "RestR", -54, -5, 14, 0),
    ("34_Injector", Roleplay.CloneWeapon.BactaInjector, "R", -48, -12, 14, 0),
    ("35_Rifle", Roleplay.CloneWeapon.DC15A, "R", -48, -12, 12, 0),
    ("36_Pistol", Roleplay.CloneWeapon.DC17, "R", -48, -12, 12, 0),
    ("37_Idle", Roleplay.CloneWeapon.None, "RestL", 56, -4, 14, 0),
    ("38_Injector", Roleplay.CloneWeapon.BactaInjector, "Hands", -7, 15, 15, 0),
    ("39_Rifle", Roleplay.CloneWeapon.DC15A, "L", -48, -17, 12, 0),
    ("40_Pistol", Roleplay.CloneWeapon.DC17, "R", 48, -12, 12, 0)
};
foreach ( var shot in shots )
{
	cancellationToken.ThrowIfCancellationRequested();
	var scene = new Scene();
	using var scope = scene.Push();
	try
	{
		var go = new GameObject( true, "Combat preview" );
		var tester = go.Components.Create<Roleplay.CloneWardrobeTester>();
		var body = scene.GetAllComponents<SkinnedModelRenderer>().First( x => x.Model.ResourceName == "human" );
		var sm = body.SceneModel;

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

		var outfit = int.Parse( shot.id.Substring( 0, 2 ) ) >= 33 ? "clone_cadet_red_1" : "l501_helmet,l501_chest,l501_legs,base_clone_belt";
		if ( !tester.Wardrobe.LoadPreset( outfit.Split( ',' ) ) ) throw new Exception( outfit );
		tester.RefreshOutfit();
		tester.Equip( shot.weapon );
		tester.Aiming = shot.focus == "ADS";
		if ( shot.focus is "Walk" or "Run" ) tester.SetPose( shot.focus );
		Step( 48 );
		if ( shot.focus == "Load" )
		{
			var floor = new GameObject( true, "Floor" ).Components.Create<ModelRenderer>();
			floor.Model = Model.Load( "models/dev/box.vmdl" );
			floor.WorldScale = new Vector3( 12, 12, .02f );
			floor.WorldPosition = Vector3.Down * floor.Model.Bounds.Maxs.z * .02f;
			floor.Tint = new Color( .2f, .29f, .38f );
			tester.Reload();
		}
		Step( shot.frames );
		foreach ( var skin in scene.GetAllComponents<SkinnedModelRenderer>() )
		{
			if ( skin == body || !skin.Enabled || !skin.GameObject.Enabled || skin.SceneModel == null ) continue;
			skin.SceneModel.MergeBones( sm );
		}

		var camera = new GameObject( true, "Studio" ).Components.Create<CameraComponent>();
		camera.BackgroundColor = new Color( .092f, .14f, .20f );
		camera.ZNear = 1;
		camera.ZFar = 500;
		camera.FieldOfView = 22;
		var anchor = tester.Rig.Weapon?.WorldTransform ?? Transform.Zero;
		var entry = Roleplay.CloneWeaponCatalog.Get( shot.weapon );
		var target = shot.focus switch
		{
			"R" => entry.SocketWorld( tester.Rig.Weapon.Model, anchor, "grip" ),
			"L" => tester.Rig.SupportTarget,
			"Hands" => (sm.GetBoneWorldTransform( "finger_middle_0_R" ).Position +
				sm.GetBoneWorldTransform( "finger_middle_0_L" ).Position) * .5f,
			"RestR" => sm.GetBoneWorldTransform( "finger_middle_0_R" ).Position,
			"RestL" => sm.GetBoneWorldTransform( "finger_middle_0_L" ).Position,
			"Tool" => anchor.PointToWorld( tester.Rig.Weapon.Model.Bounds.Center ),
			"ADS" => new Vector3( shot.yaw == 0 ? 0 : 11, -2, 56 ),
			"Load" => new Vector3( 12, 0, 34 ),
			"Full" => new Vector3( 11, 0, 49 ),
			_ => new Vector3( 10, 0, 35 )
		};
		var basis = shot.weapon != Roleplay.CloneWeapon.BactaInjector && shot.focus is "R" or "L" or "Tool" ? anchor.Rotation * entry.ModelRotation.Inverse : Rotation.Identity;
		if ( shot.focus == "ADS" && shot.yaw == 0 ) camera.FieldOfView = 9;
		camera.WorldPosition = target + basis * Rotation.From( -shot.pitch, shot.yaw, 0 ).Forward *
			(shot.width * .5f / MathF.Tan( camera.FieldOfView * MathF.PI / 360 ));
		camera.WorldRotation = Rotation.LookAt( target - camera.WorldPosition );
		void Sun( float pitch, float yaw, Color color )
		{
			var light = new GameObject( true, "Light" ).Components.Create<DirectionalLight>();
			light.LightColor = color;
			light.WorldRotation = Rotation.From( pitch, yaw, 0 );
			light.Shadows = shot.focus == "Load" && yaw == 146;
		}
		Sun( 39, 146, new Color( 1.65f, 1.57f, 1.47f ) );
		Sun( 12, -105, new Color( .75f, .89f, 1.1f ) );
		Sun( 28, 17, new Color( 1.2f, 1.45f, 1.76f ) );
		new GameObject( true, "Fill" ).Components.Create<AmbientLight>().Color = Color.White * .42f;
		using var image = new Bitmap( 900, 900 );
		camera.RenderToBitmap( image );
		System.IO.File.WriteAllBytes( System.IO.Path.Combine( folder, shot.id + ".png" ), image.ToPng() );
	}
	finally { scene.Destroy(); }
	await Task.Delay( 85, cancellationToken );
}
return folder;
