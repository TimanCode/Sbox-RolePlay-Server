using System;

namespace CloneWars.Equipment;

/// <summary>
/// Automatically synchronizes Clone Trooper modular equipment BodyGroups
/// (both in the s&amp;box Editor and at runtime):
/// - Switches dc17_holster_rig BodyGroup "KamaFit" between Standard (0, tight fit on legs)
///   and OverKama (1, expanded 360-deg fit over arc_kama) whenever arc_kama is equipped/removed.
/// - Switches clone legs BodyGroup "Belt" between Standard (0) and None (1) whenever
///   a standalone belt is equipped/removed on a showcase model.
/// - Exposes exact DC-17 holster socket transforms for inventory-driven weapon holstering.
/// </summary>
[Title( "Clone Equipment Fit Sync" )]
[Category( "CloneWars/Equipment" )]
[Icon( "checkroom" )]
public sealed class CloneEquipmentFitSync : Component, Component.ExecuteInEditor
{
	public const string KamaFitBodyGroup = "KamaFit";
	public const string BeltBodyGroup = "Belt";

	public const string SocketLeftStandard = "holster_dc17_L";
	public const string SocketRightStandard = "holster_dc17_R";
	public const string SocketLeftOverKama = "holster_dc17_kama_L";
	public const string SocketRightOverKama = "holster_dc17_kama_R";

	/// <summary>
	/// Hide the molded legs belt when the model has a standalone belt.
	/// </summary>
	[Property]
	public bool AutoHideStandardBeltWithPouches { get; set; } = true;

	/// <summary>
	/// Current detected state: true when an active arc_kama model is equipped on this character.
	/// </summary>
	public bool IsWearingKama { get; private set; }

	/// <summary>
	/// Current detected state: true when an active belt_pouches model is equipped on this character.
	/// </summary>
	public bool IsWearingBeltPouches { get; private set; }

	private int _lastStateHash;

	protected override void OnEnabled()
	{
		_lastStateHash = 0;
		SyncFit();
	}

	protected override void OnStart()
	{
		_lastStateHash = 0;
		SyncFit();
	}

	protected override void OnUpdate()
	{
		SyncFit();
	}

	/// <summary>
	/// Re-evaluates equipped clone attachments under this GameObject and updates BodyGroups.
	/// </summary>
	[Button( "Sync Equipment Fit" )]
	public void SyncFit()
	{
		var renderers = Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );

		bool hasKama = false;
		bool hasBeltPouches = false;
		bool hasBaseBelt = false;
		int hash = 17;

		foreach ( var r in renderers )
		{
			if ( !r.IsValid() || !r.Active || r.Model is null )
				continue;

			var path = r.Model.Name ?? string.Empty;
			hash = unchecked( hash * 31 + path.GetHashCode() );

			if ( path.Contains( "arc_kama", StringComparison.OrdinalIgnoreCase ) )
				hasKama = true;
			else if ( path.Contains( "belt_pouches", StringComparison.OrdinalIgnoreCase ) )
				hasBeltPouches = true;
			else if ( path.Contains( "base_clone_belt", StringComparison.OrdinalIgnoreCase ) )
				hasBaseBelt = true;
		}

		hash = unchecked( hash * 31 + (hasKama ? 1 : 0) );
		hash = unchecked( hash * 31 + (hasBeltPouches ? 2 : 0) );
		hash = unchecked( hash * 31 + (AutoHideStandardBeltWithPouches ? 4 : 0) );

		if ( hash == _lastStateHash )
			return;

		_lastStateHash = hash;
		IsWearingKama = hasKama;
		IsWearingBeltPouches = hasBeltPouches;

		foreach ( var r in renderers )
		{
			if ( !r.IsValid() || r.Model is null )
				continue;

			ApplyFit( r, hasKama, hasBeltPouches || hasBaseBelt, AutoHideStandardBeltWithPouches );
		}
	}

	// Explicit wardrobe changes don't require polling the hierarchy every frame.
	public static void ApplyFit( ModelRenderer renderer, bool hasKama, bool hideBuiltInBelt, bool syncBelt = true )
	{
		var name = renderer.Model.ResourceName;
		if ( name == "dc17_holster_rig" )
			renderer.SetBodyGroup( KamaFitBodyGroup, hasKama ? 1 : 0 );
		else if ( syncBelt && name.EndsWith( "_legs" ) && renderer.Model.Parts.Get( BeltBodyGroup ) != null )
			renderer.SetBodyGroup( BeltBodyGroup, hideBuiltInBelt ? 1 : 0 );
	}

	/// <summary>
	/// Returns the exact ModelDoc attachment socket name for the left or right DC-17 holster
	/// matching the current KamaFit state.
	/// </summary>
	public static string GetDc17HolsterSocketName( bool isLeftSide, bool overKama )
	{
		if ( overKama )
			return isLeftSide ? SocketLeftOverKama : SocketRightOverKama;

		return isLeftSide ? SocketLeftStandard : SocketRightStandard;
	}

	/// <summary>
	/// Computes the world-space Transform of the left or right empty DC-17 holster cavity
	/// so an inventory DC-17 weapon prop can snap cleanly into the active holster variant.
	/// </summary>
	public Transform? GetDc17HolsterWorldTransform( bool isLeftSide )
	{
		var rig = FindHolsterRigRenderer();
		if ( rig is null || rig.Model is null )
			return null;

		var socketName = GetDc17HolsterSocketName( isLeftSide, IsWearingKama );
		if ( IsWearingKama && rig is SkinnedModelRenderer skin && skin.SceneModel.IsValid() )
			return skin.SceneModel.GetAttachment( socketName, true );
		var localTx = rig.Model.Attachments.GetTransform( socketName );
		if ( !localTx.HasValue )
			return null;

		return rig.WorldTransform.ToWorld( localTx.Value );
	}

	/// <summary>
	/// Finds the active dc17_holster_rig ModelRenderer on this character, if equipped.
	/// </summary>
	public ModelRenderer FindHolsterRigRenderer()
	{
		foreach ( var r in Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( !r.IsValid() || !r.Active || r.Model is null )
				continue;

			if ( (r.Model.Name ?? string.Empty).Contains( "dc17_holster_rig", StringComparison.OrdinalIgnoreCase ) )
				return r;
		}

		return null;
	}
}

