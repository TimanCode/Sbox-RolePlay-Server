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
	Rotation previousHeading;
	public bool FirstPerson => mode == 2;
	bool shoulderView;
	float warehouseBlend, inventoryBlend;
	Vector3 warehouseCenter;
	public bool HideBody => pawn.Aircraft.IsValid() ? FirstPerson || pawn.StationId >= LaatSpace.Trooper && mode == 0 : offset.x < 22 && warehouseBlend < 0.18f && inventoryBlend < 0.18f;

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
	RpChat chat;
	Administration.AdminPanel administration;

	[ConCmd( "rp_admin" )]
	static void ToggleLocalAdmin()
	{
		if ( Application.IsDedicatedServer || !Game.ActiveScene.IsValid() ) return;
		foreach ( var camera in Game.ActiveScene.GetAllComponents<CharacterCamera>() )
		{
			if ( !camera.pawn.IsValid() || !camera.pawn.Local ) continue;
			camera.ToggleAdmin();
			return;
		}
		Log.Warning( "Нет активного локального персонажа" );
	}

	PersonnelPanel staff;
	PanelComponent inventory;
	Component PreviewStation => inventory.IsValid() ? inventory switch
	{
		WarehousePanel warehouse => warehouse.Cabinet,
		ProductionPanel panel when panel.Point.IsValid() && panel.Crafting => panel.Point,
		_ => null
	} : null;

	void UpdateInventory()
	{
		bool tab = Input.Keyboard.Pressed( "TAB" );
		bool use = Input.Keyboard.Pressed( "E" ) && !Input.Down( "Reload" );
		if ( inventory.IsValid() )
		{
			if ( (inventory is WarehousePanel or ProductionPanel ? use : tab) || Input.Keyboard.Pressed( "ESCAPE" ) || pawn.Life != Life.Alive || pawn.Unconscious )
				inventory.GameObject.Destroy();
			return;
		}
		bool door = Input.Keyboard.Pressed( "F" );
		if ( (!tab && !use && !door) || Watching != 0 || debug.IsValid() || pawn.Life != Life.Alive || pawn.Unconscious || pawn.DatapadOpen || staff.IsValid()
			|| (administration.IsValid() && administration.Open) ) return;
		if ( (use || door) && (pawn.Aircraft.IsValid() || pawn.Seat == Occupancy.OnFoot && pawn.NearbyAircraft().IsValid()) )
		{
			pawn.UseAircraft( door ? -1 : pawn.Aircraft.IsValid() ? 0 : Input.Down( "Run" ) ? LaatSpace.Pilot :
				Input.Down( "Duck" ) ? LaatSpace.Copilot : LaatSpace.Trooper );
			return;
		}
		if ( door ) return;
		if ( pawn.Seat == Occupancy.Seated )
		{
			if ( use ) pawn.ExitLoader();
			return;
		}
		ProductionPoint point = null;
		UnitWarehouse cabinet = null;
		if ( use )
		{
			var camera = Scene.Camera;
			if ( !camera.IsValid() ) return;
			var hit = Scene.Trace.Ray( camera.WorldPosition, camera.WorldPosition + camera.WorldRotation.Forward * 420 )
				.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
			if ( !hit.Hit ) return;
			cabinet = hit.GameObject.Components.Get<UnitWarehouse>();
			point = hit.GameObject.Components.Get<ProductionPoint>();
			if ( point.IsValid() ? !point.Near( pawn ) : !cabinet.IsValid() || !cabinet.InReach( pawn ) ) return;
		}
		var lab = Scene.GetAllComponents<CharacterLab>().FirstOrDefault();
		if ( cabinet.IsValid() && pawn.Carrying )
		{
			lab?.InventoryAction( new( "unload", Unit: cabinet.UnitId ) );
			return;
		}
		var ui = new GameObject( false, "Inventory" );
		ui.NetworkMode = NetworkMode.Never;
		ui.Components.Create<ScreenPanel>().ZIndex = 110;
		if ( point.IsValid() )
		{
			var panel = ui.Components.Create<ProductionPanel>();
			panel.Lab = lab;
			panel.Point = point;
			panel.Pawn = pawn;
			inventory = panel;
		}
		else if ( use )
		{
			var panel = ui.Components.Create<WarehousePanel>();
			panel.Lab = lab;
			panel.Cabinet = cabinet;
			panel.Pawn = pawn;
			inventory = panel;
		}
		else
		{
			var panel = ui.Components.Create<InventoryPanel>();
			panel.Presentation = GetComponent<CharacterPresentation>();
			panel.Lab = lab;
			inventory = panel;
		}
		ui.Enabled = true;
	}

	bool holstering;
	TimeSince drawing;
	bool wasOpen;

	void UpdateDatapad()
	{
		if ( Input.Keyboard.Pressed( "DOWNARROW" ) )
		{
			holstering = true;
			pawn.SetDatapad( false );
		}
		else if ( Input.Keyboard.Pressed( "UPARROW" ) && pawn.CanReadDatapad && Watching == 0
			&& !(administration.IsValid() && administration.Open) )
		{
			holstering = false;
			pawn.SetDatapad( true );
		}

		if ( pawn.DatapadOpen && !wasOpen ) drawing = 0;
		wasOpen = pawn.DatapadOpen;
		if ( holstering || !pawn.DatapadOpen || !pawn.CanReadDatapad || Watching != 0
			|| (administration.IsValid() && administration.Open) )
		{
			if ( staff.IsValid() ) staff.GameObject.Destroy();
			return;
		}
		if ( staff.IsValid() ) return;
		// In first person the hidden body may skip animation evaluation.
		if ( !GetComponent<CharacterPresentation>().DatapadReady && !(HideBody && drawing >= 1f) ) return;
		var ui = new GameObject( false, "Datapad" );
		ui.NetworkMode = NetworkMode.Never;
		ui.Components.Create<ScreenPanel>();
		staff = ui.Components.Create<PersonnelPanel>();
		staff.Pawn = pawn;
		staff.Lab = Scene.GetAllComponents<CharacterLab>().FirstOrDefault();
		ui.Enabled = true;
	}

	void ToggleAdmin()
	{
		if ( staff.IsValid() ) return;
		var endpoint = GetComponent<Administration.AdminEndpoint>();
		if ( !endpoint.IsValid() )
		{
			Log.Warning( "Компонент администрации недоступен для этого персонажа" );
			return;
		}
		if ( !administration.IsValid() )
		{
			var ui = new GameObject( false, "Administration" );
			ui.NetworkMode = NetworkMode.Never;
			ui.Components.Create<ScreenPanel>();
			administration = ui.Components.Create<Administration.AdminPanel>();
			administration.Endpoint = endpoint;
			ui.Enabled = true;
		}
		administration.Endpoint = endpoint;
		administration.Toggle();
	}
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
		if ( chat.IsValid() ) chat.Close();
		CloseStats();
		if ( inventory.IsValid() ) inventory.GameObject.Destroy();
		if ( staff.IsValid() ) staff.GameObject.Destroy();
		UpdateCursor( false );
		if ( hud.IsValid() ) hud.GameObject.Destroy();
		if ( administration.IsValid() ) administration.GameObject.Destroy();
	}

	protected override void OnUpdate()
	{
		if ( debug.IsValid() && (!pawn.Local || Networking.IsActive) ) CloseStats();
		if ( !pawn.Local ) return;
		shoulderView = false;
		if ( !chat.IsValid() ) chat = CharacterLab.LocalChat();
		if ( chat.IsValid() && !debug.IsValid() && !inventory.IsValid() && !staff.IsValid()
			&& !(administration.IsValid() && administration.Open) && chat.HandleInput() )
		{
			UpdateCursor( true );
			jump = false;
			return;
		}
		if ( !inventory.IsValid() && !staff.IsValid() && Game.IsEditor && Input.Keyboard.Pressed( "K" ) ) ToggleStats();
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
		UpdateInventory();
		hud.GameObject.Enabled = !PreviewStation.IsValid() && !(inventory.IsValid() && inventory is InventoryPanel);
		if ( !inventory.IsValid() )
		{
			UpdateDatapad();
			if ( Input.Keyboard.Pressed( "F7" ) ) ToggleAdmin();
		}
		bool menu = inventory.IsValid() || staff.IsValid() || administration.IsValid() && administration.Open;
		UpdateCursor( pawn.Life != Life.Alive || menu );
		if ( menu ) { jump = false; return; }
		if ( pawn.Unconscious ) { jump = false; return; }
		if ( previous != pawn.Seat )
		{
			ResetView();
			previous = pawn.Seat;
			if ( pawn.Aircraft.IsValid() )
			{
				previousHeading = pawn.Aircraft.RiderRotation( pawn.StationId );
				view = previousHeading.Angles().WithRoll( 0 );
			}
			jump = false;
		}
		if ( Watching == 0 && !pawn.DatapadOpen && !pawn.Carrying && pawn.Seat == Occupancy.OnFoot )
		{
			for ( int slot = 0; slot < Units.Items.QuickSlots; slot++ )
				if ( Input.Pressed( $"Slot{slot + 1}" ) ) pawn.SelectGun( slot );
			if ( Input.Pressed( "Reload" ) )
			{
				if ( Input.Down( "Use" ) || Input.Keyboard.Down( "E" ) ) pawn.ToggleWeaponSafe();
				else pawn.SelectGun( -1 );
			}
		}
		if ( pawn.Aircraft.IsValid() )
		{
			var heading = pawn.Aircraft.RiderRotation( pawn.StationId );
			if ( !pawn.HasControls ) view = (heading * previousHeading.Inverse * view.ToRotation()).Angles();
			previousHeading = heading;
		}
		view = (view + Input.AnalogLook).Normal;
		view.pitch = Math.Clamp( view.pitch, -85, 85 );
		view.roll = 0;
		if ( pawn.Life == Life.Alive && Input.Pressed( "View" ) ) Cycle();
		bool aiming = pawn.Life == Life.Alive && Input.Down( "Attack2" );
		var gun = GetComponent<CharacterPresentation>();
		shoulderView = gun.Weapon != CloneWeapon.None && pawn.CanReadDatapad && !pawn.DatapadOpen &&
			(aiming || gun.Shooting && !pawn.Reloading);
		var next = pawn.Seat == Occupancy.Seated ? new Vector2( 240, 0 ) : FirstPerson ? Vector2.Zero : aiming ? new Vector2( AimDistance, shoulderView ? 36 : 20 ) :
			new Vector2( mode == 0 ? NearDistance : FarDistance, shoulderView ? 38 : 10 );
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

	long Watching => administration.IsValid() && administration.Endpoint.IsValid()
		? administration.Endpoint.Current?.Watching ?? 0 : 0;

	protected override void OnFixedUpdate()
	{
		if ( !pawn.Local ) return;
		if ( chat.IsValid() && chat.Open || Watching != 0 || inventory.IsValid() || staff.IsValid() || debug.IsValid() || (administration.IsValid() && administration.Open) )
		{
			pawn.Send( Vector3.Zero, view, 0 );
			return;
		}
		var move = Input.AnalogMove.WithZ( 0 );
		int flags = (Input.Down( "Attack1" ) ? Trigger : 0) | (Input.Down( "Run" ) ? Run : 0) |
			(Input.Down( "Duck" ) ? Crouch : 0) | (Input.Down( "Attack2" ) ? AimButton : 0) | (jump ? Jump : 0) | (Input.Down( "Jump" ) ? Ascend : 0);
		pawn.Send( move.Length > 1 ? move.Normal : move, view, flags, offset );
		jump = false;
	}

	protected override void OnPreRender()
	{
		if ( !pawn.Local || !Scene.Camera.IsValid() ) return;
		if ( Watching != 0 )
		{
			GetComponent<CharacterPresentation>()?.PresentViewmodel( Scene.Camera, false );
			var peer = Connection.All.FirstOrDefault( c => c.SteamId == Watching );
			var targetPawn = Scene.GetAllComponents<CharacterMovement>().FirstOrDefault( p => p.Driver == peer?.Id );
			if ( targetPawn.IsValid() )
			{
				var focus = targetPawn.WorldPosition + Vector3.Up * (targetPawn.Duck ? 40 : 60);
				var aim = targetPawn.Aim.ToRotation();
				var hit = Scene.Trace.Sphere( 4, focus, focus - aim.Forward * 110 )
					.IgnoreGameObjectHierarchy( targetPawn.GameObject ).Run();
				Scene.Camera.WorldPosition = hit.EndPosition;
				Scene.Camera.WorldRotation = aim;
				return;
			}
		}
		if ( pawn.Aircraft.IsValid() )
		{
			pawn.Aircraft.View( Scene.Camera, pawn.StationId, view, mode );
			if ( hud.IsValid() ) hud.AimSight( Scene.Camera );
			GetComponent<CharacterPresentation>()?.PresentViewmodel( Scene.Camera, false );
			return;
		}
		var rotation = view.ToRotation();
		var eye = WorldPosition + Vector3.Up * (64 - 22 * GetComponent<CharacterPresentation>().Stance);
		if ( pawn.Life != Life.Alive ) eye = WorldPosition + Vector3.Up * 22;
		else if ( pawn.Duck )
		{
			var low = WorldPosition + Vector3.Up * 42;
			eye = Scene.Trace.Sphere( 4, low, eye ).IgnoreGameObjectHierarchy( GameObject ).Run().EndPosition;
		}
		var target = eye - rotation.Forward * offset.x + rotation.Right * offset.y;
		var station = PreviewStation;
		bool preview = station.IsValid() && pawn.Life == Life.Alive;
		if ( preview ) warehouseCenter = station.WorldPosition;

		warehouseBlend = pawn.Life == Life.Alive ? Math.Clamp( warehouseBlend + Time.Delta * (preview ? 1.4f : -2.5f), 0f, 1f ) : 0f;
		float t = warehouseBlend * warehouseBlend * (3 - 2 * warehouseBlend);
		if ( t > 0 )
		{
			var toward = Rotation.LookAt( (warehouseCenter - WorldPosition).WithZ( 0 ), Vector3.Up );
			var shoulder = eye - toward.Forward * 24 + toward.Right * 24 + Vector3.Up * 7;
			target = Vector3.Lerp( target, shoulder, t );
		}
		bool inspect = inventory.IsValid() && inventory is InventoryPanel;
		inventoryBlend = pawn.Life == Life.Alive
			? Math.Clamp( inventoryBlend + Time.Delta * (inspect ? 2f : -3f), 0f, 1f ) : 0f;
		float orbit = inventoryBlend * inventoryBlend * (3 - 2 * inventoryBlend);
		if ( orbit > 0 )
		{
			var center = WorldPosition + Vector3.Up * (36 - 11 * GetComponent<CharacterPresentation>().Stance);
			var facing = Rotation.LookAt( -WorldRotation.Forward, Vector3.Up );
			rotation = Rotation.Slerp( rotation, facing, orbit );
			var pivot = Vector3.Lerp( eye, center, orbit );
			var distance = Vector3.DistanceBetween( eye, target );
			var radius = 46f * Screen.Width / Screen.Height / MathF.Tan( Scene.Camera.FieldOfView * MathF.PI / 360f );
			var orbitTarget = pivot - rotation.Forward * (distance + (radius - distance) * orbit);
			target = Vector3.Lerp( target, orbitTarget, Math.Min( 1f, orbit * 4f ) );
			eye = pivot;
		}
		var trace = Scene.Trace.Sphere( 5, eye, target ).IgnoreGameObjectHierarchy( GameObject ).Run();
		Scene.Camera.WorldPosition = trace.StartedSolid ? eye : trace.EndPosition;
		if ( t > 0 )
		{
			var focus = warehouseCenter + Vector3.Up * 55;
			var look = Rotation.LookAt( focus - Scene.Camera.WorldPosition, Vector3.Up );
			rotation = Rotation.Slerp( rotation, look, t );
		}
		Scene.Camera.WorldRotation = rotation;
		if ( hud.IsValid() )
			hud.Reticle = shoulderView && t == 0 && orbit == 0;
		GetComponent<CharacterPresentation>().PresentViewmodel( Scene.Camera, FirstPerson && HideBody );
	}
}
