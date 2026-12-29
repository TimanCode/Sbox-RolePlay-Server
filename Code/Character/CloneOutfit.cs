using CloneWars.Equipment;

namespace Roleplay;

/// <summary>Local bone-merged clothing for one Human skeleton. Shared by animated and physics bodies.</summary>
internal sealed class CloneOutfit
{
	readonly SkinnedModelRenderer skin;
	readonly List<SkinnedModelRenderer> pieces = new();
	const string Base = "models/clones/shared/clone_undersuit/clone_undersuit";

	public CloneOutfit( SkinnedModelRenderer target )
	{
		skin = target;
		skin.Model = Model.Load( "models/citizen_human/human.vmdl" );
		skin.RenderType = ModelRenderer.ShadowRenderType.Off;
		skin.BodyGroups = 0; // No dithered Human pixels through the suit. Keep the animated bones.
	}

	internal void MergeFinalPose()
	{
		foreach ( var piece in pieces )
			if ( piece.Enabled ) piece.SceneModel?.MergeBones( skin.SceneModel );
	}

	public void SetVisible( bool visible )
	{
		skin.Enabled = visible;
		foreach ( var piece in pieces ) piece.Enabled = visible;
	}

	SkinnedModelRenderer Attach( Clothing item )
	{
		var piece = new GameObject( skin.GameObject, false, item.ResourceName );
		piece.NetworkMode = NetworkMode.Never;
		piece.LocalPosition = Vector3.Zero;
		piece.LocalRotation = Rotation.Identity;
		var renderer = piece.Components.Create<SkinnedModelRenderer>();
		renderer.Model = Model.Load( item.HumanAltModel );
		if ( !string.IsNullOrEmpty( item.MaterialGroup ) )
			renderer.MaterialGroup = item.MaterialGroup;
		renderer.DeformationMode = item.DeformationMode;
		renderer.BoneMergeTarget = skin;
		renderer.Enabled = skin.Enabled;
		pieces.Add( renderer );
		piece.Enabled = true;
		return renderer;
	}

	SkinnedModelRenderer Suit( string suffix = "" ) =>
		Attach( ResourceLibrary.Get<Clothing>( Base + suffix + ".clothing" ) );

	void Underlayer( bool closedHelmet, string chest, string legs, bool split, bool sealedGloves )
	{
		// The sealed shirt includes gloves and a higher neck. Keep its bottom only on bare legs.
		if ( chest == null && (closedHelmet || sealedGloves) )
		{
			if ( !closedHelmet ) Suit().SetBodyGroup( "Suit", 1 );
			var sealedSuit = Suit( "_nohead" );
			if ( legs == null ) return;
			sealedSuit.SetBodyGroup( "Bottom", 1 );
		}
		else if ( chest == null && legs == null && !split )
		{
			Suit();
			return;
		}
		else
		{
			// Modular shirt and trousers don't include a head. Keep just the fitted head from the suit.
			if ( !closedHelmet ) Suit().SetBodyGroup( "Suit", 1 );
			// Officer cloth replaces the lining, including the hands at the tunic cuffs.
			if ( chest != "clone_officer_chest" )
				Suit( "_chest" ).SetBodyGroup( "Fit", chest == null ? 0 : 1 );
		}
		if ( legs != "clone_officer_legs" )
			Suit( "_legs" ).SetBodyGroup( "Fit", legs == null ? 0 : 1 );
	}

	public void Dress( Clothing[] items )
	{
		foreach ( var old in pieces )
		{
			old.Enabled = false;
			old.GameObject.Destroy();
		}
		pieces.Clear();
		var slots = items.Select( CloneWardrobe.Slot ).ToHashSet();
		// The cadet visor is translucent and is designed to show the face.
		bool closed = slots.Contains( "helmet" ) && !items.Any( c => c.ResourceName == "clone_cadet_helmet" );
		string Worn( string slot ) => items.FirstOrDefault( c => CloneWardrobe.Slot( c ) == slot )?.ResourceName;
		var chest = Worn( "chest" );
		var legs = Worn( "legs" );
		bool kama = slots.Contains( "kama" );
		if ( !slots.Contains( "uniform" ) )
			Underlayer( closed, chest, legs,
				slots.Contains( "base_chest" ) || slots.Contains( "base_legs" ),
				items.Any( c => c.ResourceName == "clone_undersuit_nohead" ) );

		foreach ( var item in items )
		{
			var slot = CloneWardrobe.Slot( item );
			if ( slot is "base" or "base_chest" or "base_legs" ) continue;
			var part = Attach( item );
			if ( slot == "kama" ) part.GameObject.Components.Create<CloneKamaDrape>();
			if ( slot == "rank_plaque" && chest == "clone_officer_chest" )
				part.GameObject.Components.Create<CloneOfficerPlaqueFit>();
			if ( item.ResourceName == "clone_officer_chest" )
			{
				// Only the matching trousers leave room for the long hem.
				if ( legs != "clone_officer_legs" || kama || slots.Contains( "belt" ) )
					part.Morphs.Set( "tuck", 1f );
				else
					part.GameObject.Components.Create<CloneTunicDrape>();
			}
			if ( item.ResourceName == "clone_officer_legs" )
			{
				if ( chest == null ) part.Morphs.Set( "waist", 1f );
				else if ( chest != "clone_officer_chest" ) part.Morphs.Set( "armor_waist", 1f );
				if ( kama ) part.Morphs.Set( "kama_fit", 1f );
			}
			// Modular legs always leave the waist free, even when the belt slot is empty.
			CloneEquipmentFitSync.ApplyFit( part, kama, hideBuiltInBelt: true );
			if ( slot == "uniform" && closed )
			{
				// The cadet is one mesh with separate face and eye materials.
				for ( int i = 0; i < part.Materials.Count; ++i )
				{
					var name = part.Materials.GetOriginal( i ).Name;
					if ( name.EndsWith( "/cadet_face.vmat" ) || name.EndsWith( "/cadet_eyes.vmat" ) )
						part.Materials.SetOverride( i, Material.Load( "materials/tools/toolsinvisible.vmat" ) );
				}
			}
		}
	}
}
