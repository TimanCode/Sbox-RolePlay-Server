using System;
using Roleplay;

namespace CloneWars.Equipment;

public enum CloneAnimTestPreset
{
	AutoCycleAll = 0,
	Idle = 1,
	Walk = 2,
	Run = 3,
	Sprint = 4,
	CrouchIdle = 5,
	CrouchWalk = 6,
	RifleAimAndLook = 7,
	PistolAim = 8,
	LeanAndLook = 9,
	SitChair = 10,
	SitGround = 11,
	Climb = 12,
	JumpLoop = 13,
}

/// <summary>
/// Drives s&amp;box human.ag animations on a Clone Trooper SkinnedModelRenderer
/// (both in Editor and Play mode) and ensures every child armor/attachment
/// SkinnedModelRenderer has BoneMergeTarget bound to the animated character body.
/// </summary>
[Title( "Clone Animation Tester" )]
[Category( "CloneWars/Equipment" )]
[Icon( "directions_run" )]
public sealed class CloneAnimationTester : Component, Component.ExecuteInEditor
{
	[Property]
	public CloneAnimTestPreset Preset { get; set; } = CloneAnimTestPreset.AutoCycleAll;

	[Property]
	public float CycleIntervalSeconds { get; set; } = 3.5f;

	[Property]
	public bool AnimateInEditor { get; set; } = true;

	[Property]
	public string ActivePresetName { get; private set; } = "Idle";

	private SkinnedModelRenderer _body;
	private float _elapsed;

	private static readonly CloneAnimTestPreset[] CycleOrder =
	[
		CloneAnimTestPreset.Idle,
		CloneAnimTestPreset.Walk,
		CloneAnimTestPreset.Run,
		CloneAnimTestPreset.Sprint,
		CloneAnimTestPreset.CrouchIdle,
		CloneAnimTestPreset.CrouchWalk,
		CloneAnimTestPreset.RifleAimAndLook,
		CloneAnimTestPreset.PistolAim,
		CloneAnimTestPreset.LeanAndLook,
		CloneAnimTestPreset.SitChair,
		CloneAnimTestPreset.SitGround,
		CloneAnimTestPreset.Climb,
		CloneAnimTestPreset.JumpLoop,
	];

	protected override void OnEnabled()
	{
		BindBodyAndBoneMerge();
	}

	protected override void OnStart()
	{
		BindBodyAndBoneMerge();
	}

	[Button( "Bind All BoneMerge Attachments" )]
	public void BindBodyAndBoneMerge()
	{
		_body = Components.Get<SkinnedModelRenderer>();
		if ( !_body.IsValid() )
			return;

		HumanAnimation.Bind( _body );
		// Hide the underlying naked citizen_human skin mesh (same as ClothingContainer HideBody)
		// while keeping the skeleton & AnimGraph active for all BoneMerge armor children.
		_body.SetBodyGroup( "head", 1 );
		_body.SetBodyGroup( "chest", 1 );
		_body.SetBodyGroup( "legs", 1 );
		_body.SetBodyGroup( "hands", 1 );
		_body.SetBodyGroup( "feet", 1 );
		_body.BodyGroups = 0;

		foreach ( var child in GameObject.Children )
		{
			var smr = child.Components.Get<SkinnedModelRenderer>();
			if ( smr.IsValid() && smr != _body )
			{
				smr.BoneMergeTarget = _body;
				smr.UseAnimGraph = false;
			}
		}
	}

	protected override void OnUpdate()
	{
		if ( !Game.IsPlaying && !AnimateInEditor )
			return;

		if ( !_body.IsValid() )
		{
			BindBodyAndBoneMerge();
			if ( !_body.IsValid() )
				return;
		}

		_elapsed += Time.Delta;

		var active = Preset;
		if ( active == CloneAnimTestPreset.AutoCycleAll )
		{
			float step = MathF.Max( 1.0f, CycleIntervalSeconds );
			int idx = (int)(_elapsed / step) % CycleOrder.Length;
			active = CycleOrder[idx];
		}

		ActivePresetName = active.ToString();
		ApplyAnimParams( _body, active, _elapsed );
	}

	private static void ApplyAnimParams( SkinnedModelRenderer body, CloneAnimTestPreset preset, float t )
	{
		if ( !body.Animation.IsValid ) return;
		var parameters = body.Animation.Parameters;
		bool climbing = preset == CloneAnimTestPreset.Climb;
		bool jumping = preset == CloneAnimTestPreset.JumpLoop;
		float speed = preset switch
		{
			CloneAnimTestPreset.Walk => 110,
			CloneAnimTestPreset.Run => 220,
			CloneAnimTestPreset.Sprint => 340,
			CloneAnimTestPreset.CrouchWalk => 95,
			CloneAnimTestPreset.JumpLoop => 200,
			_ => 0
		};
		float vertical = climbing ? 85 : jumping ? MathF.Sin( t * 4 ) * 120 : 0;
		var velocity = new Vector3( speed, 0, vertical );
		HumanAnimation.Motion( parameters, Rotation.Identity, velocity, velocity );
		parameters.Set( "b_grounded", !climbing && !jumping );
		parameters.Set( "b_climb", climbing );
		parameters.Set( "b_jump", jumping );
		parameters.Set( "b_noclip", false );
		parameters.Set( "duck", preset switch
		{
			CloneAnimTestPreset.CrouchIdle or CloneAnimTestPreset.CrouchWalk => 1f,
			CloneAnimTestPreset.LeanAndLook => 0.55f,
			_ => 0f
		} );
		parameters.Set( "holdtype", preset switch
		{
			CloneAnimTestPreset.PistolAim => "pistol",
			CloneAnimTestPreset.Sprint or CloneAnimTestPreset.CrouchIdle or
				CloneAnimTestPreset.CrouchWalk or CloneAnimTestPreset.RifleAimAndLook => "rifle",
			_ => "none"
		} );
		parameters.Set( "sit", preset switch
		{
			CloneAnimTestPreset.SitChair => "sitting_01",
			CloneAnimTestPreset.SitGround => "sitting_ground_01",
			_ => "not_sitting"
		} );

		(float yaw, float pitch) = preset switch
		{
			CloneAnimTestPreset.RifleAimAndLook => (MathF.Sin( t * 1.8f ) * 65, MathF.Cos( t * 1.3f ) * 35),
			CloneAnimTestPreset.PistolAim => (MathF.Sin( t * 2.2f ) * 55, -10f),
			CloneAnimTestPreset.LeanAndLook => (MathF.Sin( t * 1.2f ) * 75, -55f + MathF.Sin( t * 1.6f ) * 25),
			_ => (0f, 0f)
		};
		HumanAnimation.Look( parameters, yaw, pitch, 1, 1 );
	}
}
