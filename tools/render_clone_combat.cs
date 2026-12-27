// Run with sbox-cli run_csharp. Render in disposable scenes, never the active editor scene.
var folder = System.IO.Path.GetFullPath( System.IO.Path.Combine( Project.Current.RootDirectory.FullName, "../workbench/out/clone_combat" ) );
System.IO.Directory.CreateDirectory( folder );
var shots = new (string id, Roleplay.CloneWeapon weapon, int yaw, int frames, float width, float height, float forward)[]
{
	("01_rest", Roleplay.CloneWeapon.None, -22, 0, 82, 36, 0),
	("02_pistol", Roleplay.CloneWeapon.DC17, -45, 0, 52, 48, 6),
	("03_dual", Roleplay.CloneWeapon.DualDC17, -9, 0, 53, 48, 6),
	("04_rifle", Roleplay.CloneWeapon.DC15A, -58, 0, 73, 45, 16),
	("05_aim", Roleplay.CloneWeapon.DC15A, 68, 0, 69, 49, 18),
	("06_heavy", Roleplay.CloneWeapon.Z6, -46, 0, 61, 43, 13),
	("07_launcher", Roleplay.CloneWeapon.RPS6, 65, 0, 62, 49, 7),
	("08_throw", Roleplay.CloneWeapon.BactaGrenade, -38, 9, 55, 51, 1),
	("09_cutter", Roleplay.CloneWeapon.PlasmaCutter, -50, 0, 47, 51, 6),
	("10_inject", Roleplay.CloneWeapon.BactaInjector, 62, 15, 49, 51, 8),
	("11_jump", Roleplay.CloneWeapon.DC15A, -48, 11, 83, 34, 11),
	("12_reload", Roleplay.CloneWeapon.DC15A, 48, 31, 62, 45, 11),
	("13_pad", Roleplay.CloneWeapon.DC15A, 34, 55, 47, 51, 5),
	("14_fire", Roleplay.CloneWeapon.DC17, -62, 3, 46, 55, 11),
	("15_support", Roleplay.CloneWeapon.Z6, 57, 0, 71, 45, 19),
	("16_side", Roleplay.CloneWeapon.RPS6, 16, 0, 57, 52, 10)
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

		var outfit = shot.id == "03_dual" ? "rex_helmet,rex_chest,rex_legs,belt_pouches,dc17_holster_rig" :
			"l501_helmet,l501_chest,l501_legs,base_clone_belt";
		if ( !tester.Wardrobe.LoadPreset( outfit.Split( ',' ) ) ) throw new Exception( outfit );
		tester.RefreshOutfit();
		tester.Equip( shot.weapon );
		tester.Aiming = shot.id is "05_aim" or "14_fire" or "16_side";
		Step( 48 );
		switch ( shot.id )
		{
			case "08_throw": case "10_inject": case "14_fire": tester.Fire(); break;
			case "11_jump": tester.Jump(); break;
			case "12_reload": tester.Reload(); break;
			case "13_pad": tester.Datapad = true; break;
		}
		Step( shot.frames );

		if ( tester.Datapad )
		{
			var pad = scene.GetAllComponents<Roleplay.DatapadGrip>().First();
			foreach ( var method in new[] { "OnStart", "OnPreRender" } )
				pad.GetType().GetMethod( method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance ).Invoke( pad, null );
		}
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
		var target = sm.Transform.Position + new Vector3( shot.forward, 0, shot.height );
		camera.WorldPosition = target + Rotation.FromYaw( shot.yaw ).Forward * (shot.width * 2.57f) + Vector3.Up * 7;
		camera.WorldRotation = Rotation.LookAt( target - camera.WorldPosition );
		void Sun( float pitch, float yaw, Color color )
		{
			var light = new GameObject( true, "Light" ).Components.Create<DirectionalLight>();
			light.LightColor = color;
			light.WorldRotation = Rotation.From( pitch, yaw, 0 );
			light.Shadows = false;
		}
		Sun( 39, 146, new Color( 1.65f, 1.57f, 1.47f ) );
		Sun( 12, -105, new Color( .75f, .89f, 1.1f ) );
		Sun( 28, 17, new Color( 1.2f, 1.45f, 1.76f ) );
		new GameObject( true, "Fill" ).Components.Create<AmbientLight>().Color = Color.White * .42f;
		using var image = new Bitmap( 1200, 1200 );
		camera.RenderToBitmap( image );
		System.IO.File.WriteAllBytes( System.IO.Path.Combine( folder, shot.id + ".png" ), image.ToPng() );
	}
	finally { scene.Destroy(); }
	await Task.Delay( 85, cancellationToken );
}
return folder;
