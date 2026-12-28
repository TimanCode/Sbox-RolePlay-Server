// Run via sbox-cli run_csharp. The temporary scene never replaces or saves the edited scene.
var scene = new Scene();
using var scope = scene.Push();
try
{
	var root = new GameObject( false, "Wardrobe test" );
	var w = root.Components.Create<Roleplay.CloneWardrobe>();
	var movement = root.Components.Create<Roleplay.CharacterMovement>();
	typeof(Roleplay.CharacterMovement).GetProperty( "Driver" ).SetValue( movement, Connection.Local.Id );
	var camera = root.Components.Create<Roleplay.CharacterCamera>();
	var p = root.Components.Create<Roleplay.CharacterPresentation>();
	root.Enabled = true;
	const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
	void Call( Component c, string method ) => c.GetType().GetMethod( method, flags ).Invoke( c, null );
	void Update() => Call( p, "OnUpdate" );
	void Mode( Roleplay.Locomotion mode ) => typeof(Roleplay.CharacterMovement).GetProperty( "Mode" ).SetValue( movement, mode );
	SkinnedModelRenderer[] Visible() => scene.GetAllComponents<SkinnedModelRenderer>().Where( x => x.Enabled ).ToArray();
	SkinnedModelRenderer Part( string name ) => Visible().Single( x =>
		x.GameObject.Name == name || (name == "human" && x.Model.ResourceName == "human") );
	int checks = 0;
	void Check( bool ok, string detail )
	{
		if ( !ok ) throw new Exception( detail );
		++checks;
	}
	Call( camera, "OnStart" );
	Call( p, "OnStart" );
	Update();
	Check( Part( "human" ).BodyGroups == 0 && Part( "clone_undersuit" ).BoneMergeTarget == Part( "human" ) &&
		Visible().Length == 2, "Bare character" );
	ConsoleSystem.Run( "clone_wear l501_chest" );
	Update();
	Check( Part( "clone_undersuit" ).GetBodyGroup( "Suit" ) == 1 &&
		Part( "clone_undersuit_chest" ).GetBodyGroup( "Fit" ) == 1 &&
		Part( "clone_undersuit_legs" ).GetBodyGroup( "Fit" ) == 0, "Chest only" );
	ConsoleSystem.Run( "clone_remove chest" );
	Check( w.Outfit == "", "Slot removal" );
	ConsoleSystem.Run( "clone_preset l501_helmet,standard_legs" );
	Update();
	Check( Part( "clone_undersuit_nohead" ).GetBodyGroup( "Bottom" ) == 1 &&
		Part( "clone_undersuit_legs" ).GetBodyGroup( "Fit" ) == 1, "Helmet with leg plates" );
	Check( Part( "standard_legs" ).GetBodyGroup( "Belt" ) == 1, "Bare waist" );
	Check( w.Equip( "base_clone_belt" ), "Original belt" );
	Update();
	Check( Part( "base_clone_belt" ).BoneMergeTarget == Part( "human" ) &&
		Part( "standard_legs" ).GetBodyGroup( "Belt" ) == 1, "Standalone belt only" );
	Check( w.Equip( "belt_pouches" ) && !w.Outfit.Contains( "base_clone_belt" ) &&
		w.Equip( "base_clone_belt_shadow" ) && !w.Outfit.Contains( "belt_pouches" ), "Belt replacement" );
	Check( w.LoadPreset( new[] { "base_clone_belt" } ), "Belt over undersuit" );
	Update();
	Check( Part( "base_clone_belt" ).BoneMergeTarget == Part( "clone_undersuit" ).BoneMergeTarget &&
		Visible().Length == 3, "Belt without armor" );
	var names = "l501_helmet,rex_chest,standard_legs,arc_pauldron,rank_plaque,arc_kama,belt_pouches,dc17_holster_rig,chest_ammo_rig,rangefinder_antenna,commander_visor,arc_backpack".Split( ',' );
	Check( w.LoadPreset( names ), "Mixed preset" );
	Update();
	Check( w.GetEquipped().Length == names.Length && names.All( n => Part( n ).BoneMergeTarget == Part( "human" ) ), "Mixed renderers" );
	Check( Part( "standard_legs" ).GetBodyGroup( "Belt" ) == 1 && Part( "dc17_holster_rig" ).GetBodyGroup( "KamaFit" ) == 1, "Fit enabled" );
	var before = w.Outfit;
	Check( !w.LoadPreset( new[] { "clone_officer", "models/citizen_human/human.vmdl" } ) && w.Outfit == before, "Atomic invalid preset" );
	Mode( Roleplay.Locomotion.Ragdoll );
	Update();
	Check( scene.GetAllComponents<ModelPhysics>().Count() == 1 && Visible().Length == names.Length + 3 &&
		names.All( n => Part( n ).BoneMergeTarget == Part( "human" ) ), "Ragdoll copy" );
	Check( w.Unequip( "arc_kama" ) && w.Toggle( Roleplay.CloneWardrobe.Resolve( "belt_pouches" ) ), "Remove accessories" );
	Update();
	Check( Part( "standard_legs" ).GetBodyGroup( "Belt" ) == 1 && Part( "dc17_holster_rig" ).GetBodyGroup( "KamaFit" ) == 0, "Ragdoll fit restored" );
	Mode( Roleplay.Locomotion.Grounded );
	typeof(Roleplay.CharacterCamera).GetField( "offset", flags ).SetValue( camera, Vector2.Zero );
	Update();
	Check( Visible().Length == 0, "First-person visibility" );
	Call( camera, "ResetView" );
	Update();
	Check( Visible().Length == names.Length + 1, "Third-person visibility" );
	Check( w.Equip( "models/legion501/l501_chest.clothing" ) && w.GetEquipped().Length == names.Length - 2 &&
		!w.Outfit.Contains( "rex_chest" ), "Only chest replaced" );
	Check( w.LoadPreset( "clone_officer_rank_al,clone_officer_cap,clone_officer_holster,rank_plaque,arc_kama,belt_pouches,officer_pauldron".Split( ',' ) ), "Officer preset" );
	Update();
	var officer = Part( "clone_officer_rank_al" );
	Check( Visible().Length == 8 && officer.GetBodyGroup( "Rank" ) == 1 && officer.GetBodyGroup( "Holster" ) == 1 &&
		officer.GetBodyGroup( "Cap" ) == 1 && officer.GetBodyGroup( "Head" ) == 0, "Officer overrides" );
	w.Equip( "l501_helmet" );
	Update();
	Check( Part( "clone_officer_rank_al" ).GetBodyGroup( "Head" ) == 1 && !w.Outfit.Contains( "clone_officer_cap" ), "Officer helmet" );
	w.Equip( "clone_cadet_red" );
	Update();
	Check( Part( "clone_cadet_red_1" ).Materials.HasOverride( 1 ), "Opaque cadet helmet" );
	w.Equip( "clone_cadet_helmet" );
	Update();
	Check( !Part( "clone_cadet_red_1" ).Materials.HasOverride( 1 ), "Transparent cadet visor" );
	ConsoleSystem.Run( "clone_undress" );
	Update();
	Check( Visible().Length == 2 && Part( "clone_undersuit" ).GetBodyGroup( "Suit" ) == 0 && w.Outfit == "", "Reset" );
	var all = Roleplay.CloneWardrobe.Catalog.ToArray();
	foreach ( var c in all )
	{
		cancellationToken.ThrowIfCancellationRequested();
		Check( Roleplay.CloneWardrobe.Resolve( c.ResourceName ) == c && w.LoadPreset( new[] { c.ResourcePath } ) &&
			w.GetEquipped().Single() == c, c.ResourcePath );
		Update();
		var renderer = Part( c.ResourceName );
		Check( renderer.Model.Name == c.HumanAltModel && renderer.BoneMergeTarget == Part( "human" ) &&
			(renderer.MaterialGroup ?? "") == (c.MaterialGroup ?? "") &&
			renderer.DeformationMode == SkinnedModelRenderer.DeformationModeType.None, c.ResourceName );
		if ( Roleplay.CloneWardrobe.Slot( c ) == "legs" )
			Check( renderer.GetBodyGroup( "Belt" ) == 1, $"Bare waist on {c.ResourceName}" );
		if ( Roleplay.CloneWardrobe.Slot( c ) == "kama" )
		{
			var morphs = Enumerable.Range( 0, renderer.Model.MorphCount ).Select( renderer.Model.GetMorphName );
			Check( renderer.GameObject.GetComponent<CloneWars.Equipment.CloneKamaDrape>().IsValid() &&
				morphs.ToHashSet().SetEquals( new[] { "lift_L", "lift_R" } ) &&
				renderer.Model.Bones.AllBones.Select( b => b.Name ).ToHashSet().IsSupersetOf(
					new[] { "pelvis", "leg_upper_L", "leg_upper_R", "leg_lower_L", "leg_lower_R" } ),
				$"Panel rig on {c.ResourceName}" );
		}
	}
	var preview = new GameObject( true, "Wardrobe animation preview" );
	var tester = preview.Components.Create<Roleplay.CloneWardrobeTester>();
	var body = preview.GetComponentsInChildren<SkinnedModelRenderer>( true )
		.Single( x => x.Model.ResourceName == "human" );
	tester.Equip( Roleplay.CloneWeapon.DC15A );
	foreach ( var clip in Roleplay.CloneWardrobeTester.Bf2Sequences )
	{
		tester.SetPose( clip );
		body.SceneModel.Update( 1f / 30 );
		tester.FinishPose( 1f / 30 );
		Check( body.Sequence.Name == clip && body.Sequence.TimeNormalized > 0 &&
			body.Sequence.Looping && tester.Rig.Weapon.Enabled, clip );
		var pelvis = body.SceneModel.GetBoneWorldTransform( body.Model.Bones.GetBone( "pelvis" ).Index );
		Check( pelvis.Position.z is > 0 and < 55, $"Wardrobe scale for {clip}" );
	}
	tester.SetPose( "Walk" );
	Check( body.Model.ResourceName == "human" && body.UseAnimGraph && body.Animation.IsValid,
		"Return from BF2 preview to Human locomotion" );
	return new { checks, registered = all.Length };
}
finally
{
	scene.Destroy();
}
