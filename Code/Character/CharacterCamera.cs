using System;
using static Roleplay.CharacterMovement;

namespace Roleplay;

public sealed class CharacterCamera : Component
{
	[Property] public float NearDistance { get; set; } = 105;
	[Property] public float FarDistance { get; set; } = 185;
	[Property] public float AimDistance { get; set; } = 68;
	[Property] public float TransitionSeconds { get; set; } = 0.32f;
	Vector2 offset, startOffset, targetOffset;
	float progress;
	CharacterMovement pawn;
	Angles view;
	int mode;
	bool jump;
	Occupancy previous;
	public bool FirstPerson => mode == 2;
	public bool HideBody => offset.x < 22;

	protected override void OnStart()
	{
		pawn = GetComponent<CharacterMovement>();
		ResetView();
	}

	void ResetView()
	{
		mode = 0;
		offset = startOffset = targetOffset = new Vector2( NearDistance, 10 );
		progress = 1;
	}

	StatsDebug debug;
	MouseVisibility previousMouse;

	public void ToggleStats()
	{
		if ( debug.IsValid() )
		{
			CloseStats();
			return;
		}
		if ( !Game.IsEditor || Networking.IsActive || !pawn.Local || !CharacterLab.Authority ) return;
		var stats = GetComponent<CharacterStats>();
		if ( stats?.Reader == null ) return;
		var ui = new GameObject( false, "Stats • K" );
		ui.Components.Create<ScreenPanel>();
		debug = ui.Components.Create<StatsDebug>();
		debug.Stats = stats;
		debug.Close = CloseStats;
		previousMouse = Mouse.Visibility;
		Mouse.Visibility = MouseVisibility.Visible;
		jump = false;
		ui.Enabled = true;
	}

	void CloseStats()
	{
		if ( !debug.IsValid() ) return;
		debug.GameObject.Destroy();
		debug = null;
		Mouse.Visibility = previousMouse;
	}

	LifeHud hud;
	bool cursor;
	MouseVisibility priorCursor;
	void UpdateCursor( bool show )
	{
		if ( cursor == show ) return;
		cursor = show;
		if ( show ) priorCursor = Mouse.Visibility;
		Mouse.Visibility = show ? MouseVisibility.Visible : priorCursor;
	}

	protected override void OnDisabled()
	{
		CloseStats();
		UpdateCursor( false );
		if ( hud.IsValid() ) hud.GameObject.Destroy();
	}

	protected override void OnUpdate()
	{
		if ( debug.IsValid() && (!pawn.Local || Networking.IsActive) ) CloseStats();
		if ( !pawn.Local ) return;
		if ( Game.IsEditor && Input.Keyboard.Pressed( "K" ) ) ToggleStats();
		if ( debug.IsValid() ) return;
		if ( !hud.IsValid() )
		{
			var panel = new GameObject( false, "Life HUD" );
			panel.NetworkMode = NetworkMode.Never;
			panel.Components.Create<ScreenPanel>();
			hud = panel.Components.Create<LifeHud>();
			hud.Pawn = pawn;
			hud.Stats = GetComponent<CharacterStats>();
			panel.Enabled = true;
		}
		UpdateCursor( pawn.Life != Life.Alive );
		if ( pawn.Unconscious ) { jump = false; return; }
		if ( previous != pawn.Seat )
		{
			ResetView();
			previous = pawn.Seat;
			jump = false;
		}
		view = (view + Input.AnalogLook).Normal;
		view.pitch = Math.Clamp( view.pitch, -85, 85 );
		view.roll = 0;
		if ( pawn.Life == Life.Alive && Input.Pressed( "View" ) ) Cycle();
		bool aiming = pawn.Life == Life.Alive && Input.Down( "Attack2" );
		var next = FirstPerson ? Vector2.Zero : aiming ? new Vector2( AimDistance, 20 ) :
			new Vector2( mode == 0 ? NearDistance : FarDistance, 10 );
		if ( next != targetOffset )
		{
			startOffset = offset;
			targetOffset = next;
			progress = 0;
		}
		progress = Math.Min( 1, progress + Time.Delta / Math.Max( TransitionSeconds, 0.001f ) );
		float blend = progress * progress * (3 - 2 * progress);
		offset = startOffset + (targetOffset - startOffset) * blend;
		jump |= Input.Pressed( "Jump" );
	}

	public void Cycle() => mode = (mode + 1) % 3;

	protected override void OnFixedUpdate()
	{
		if ( !pawn.Local ) return;
		if ( debug.IsValid() )
		{
			pawn.Send( Vector3.Zero, view, 0 );
			return;
		}
		var move = Input.AnalogMove.WithZ( 0 );
		int flags = (Input.Down( "Run" ) ? Run : 0) |
			(Input.Down( "Duck" ) ? Crouch : 0) | (Input.Down( "Attack2" ) ? AimButton : 0) | (jump ? Jump : 0);
		pawn.Send( move.Length > 1 ? move.Normal : move, view, flags );
		jump = false;
	}

	protected override void OnPreRender()
	{
		if ( !pawn.Local || !Scene.Camera.IsValid() ) return;
		var rotation = view.ToRotation();
		var eye = WorldPosition + Vector3.Up * (64 - 22 * GetComponent<CharacterPresentation>().Stance);
		if ( pawn.Life != Life.Alive ) eye = WorldPosition + Vector3.Up * 22;
		else if ( pawn.Duck )
		{
			var low = WorldPosition + Vector3.Up * 42;
			eye = Scene.Trace.Sphere( 4, low, eye ).IgnoreGameObjectHierarchy( GameObject ).Run().EndPosition;
		}
		var target = eye - rotation.Forward * offset.x + rotation.Right * offset.y;
		var trace = Scene.Trace.Sphere( 5, eye, target ).IgnoreGameObjectHierarchy( GameObject ).Run();
		Scene.Camera.WorldPosition = trace.StartedSolid ? eye : trace.EndPosition;
		Scene.Camera.WorldRotation = rotation;
	}
}
