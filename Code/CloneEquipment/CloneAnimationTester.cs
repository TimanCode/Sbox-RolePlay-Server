using System;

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
/// Drives s&amp;box human.vanmgrph animations on a Clone Trooper SkinnedModelRenderer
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

		_body.UseAnimGraph = true;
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
		// Reset defaults every frame so preset transitions stay crisp
		body.Set( "b_grounded", true );
		body.Set( "b_noclip", false );
		body.Set( "b_climb", false );
		body.Set( "b_jump", false );
		body.Set( "duck", 0.0f );
		body.Set( "sit", 0 );
		body.Set( "holdtype", 0 );
		body.Set( "move_x", 0.0f );
		body.Set( "move_y", 0.0f );
		body.Set( "move_z", 0.0f );
		body.Set( "move_groundspeed", 0.0f );
		body.Set( "wish_x", 0.0f );
		body.Set( "wish_y", 0.0f );
		body.Set( "wish_groundspeed", 0.0f );
		body.Set( "aim_body_pitch", 0.0f );
		body.Set( "aim_body", new Vector3( 100f, 0f, 0f ) );
		body.Set( "aim_head", new Vector3( 100f, 0f, 0f ) );
		body.Set( "aim_eyes", new Vector3( 100f, 0f, 0f ) );

		switch ( preset )
		{
			case CloneAnimTestPreset.Idle:
				break;

			case CloneAnimTestPreset.Walk:
				body.Set( "move_x", 110f );
				body.Set( "wish_x", 110f );
				body.Set( "move_groundspeed", 110f );
				body.Set( "wish_groundspeed", 110f );
				break;

			case CloneAnimTestPreset.Run:
				body.Set( "move_x", 220f );
				body.Set( "wish_x", 220f );
				body.Set( "move_groundspeed", 220f );
				body.Set( "wish_groundspeed", 220f );
				break;

			case CloneAnimTestPreset.Sprint:
				body.Set( "move_x", 340f );
				body.Set( "wish_x", 340f );
				body.Set( "move_groundspeed", 340f );
				body.Set( "wish_groundspeed", 340f );
				body.Set( "holdtype", 2 );
				break;

			case CloneAnimTestPreset.CrouchIdle:
				body.Set( "duck", 1.0f );
				body.Set( "holdtype", 2 );
				break;

			case CloneAnimTestPreset.CrouchWalk:
				body.Set( "duck", 1.0f );
				body.Set( "holdtype", 2 );
				body.Set( "move_x", 95f );
				body.Set( "wish_x", 95f );
				body.Set( "move_groundspeed", 95f );
				body.Set( "wish_groundspeed", 95f );
				break;

			case CloneAnimTestPreset.RifleAimAndLook:
			{
				float yaw = MathF.Sin( t * 1.8f ) * 65f;
				float pitch = MathF.Cos( t * 1.3f ) * 35f;
				var look = new Vector3( 100f, yaw, pitch );
				body.Set( "holdtype", 2 );
				body.Set( "aim_body", look );
				body.Set( "aim_head", look );
				body.Set( "aim_eyes", look );
				body.Set( "aim_body_pitch", pitch * 0.6f );
				break;
			}

			case CloneAnimTestPreset.PistolAim:
			{
				float yaw = MathF.Sin( t * 2.2f ) * 55f;
				var look = new Vector3( 100f, yaw, 10f );
				body.Set( "holdtype", 1 );
				body.Set( "aim_body", look );
				body.Set( "aim_head", look );
				break;
			}

			case CloneAnimTestPreset.LeanAndLook:
			{
				// Extreme forward pitch/lean + sweeping head look (reproduces backpack/rangefinder lean test)
				float pitch = -55f + MathF.Sin( t * 1.6f ) * 25f;
				float yaw = MathF.Sin( t * 1.2f ) * 75f;
				var look = new Vector3( 80f, yaw, pitch );
				body.Set( "duck", 0.55f );
				body.Set( "aim_body_pitch", -45f );
				body.Set( "aim_body", look );
				body.Set( "aim_head", look );
				break;
			}

			case CloneAnimTestPreset.SitChair:
				body.Set( "sit", 1 );
				break;

			case CloneAnimTestPreset.SitGround:
				body.Set( "sit", 4 );
				break;

			case CloneAnimTestPreset.Climb:
				body.Set( "b_grounded", false );
				body.Set( "b_climb", true );
				body.Set( "move_z", 85f );
				body.Set( "wish_z", 85f );
				break;

			case CloneAnimTestPreset.JumpLoop:
				body.Set( "b_grounded", false );
				body.Set( "b_jump", true );
				body.Set( "move_x", 200f );
				body.Set( "move_z", MathF.Sin( t * 4.0f ) * 120f );
				break;
		}
	}
}
