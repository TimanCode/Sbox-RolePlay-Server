using System;
using System.Collections.Generic;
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
	Angles view, orbitOffset;
	bool freeLook;
	LaatInstruments instruments;
	LaatContextMenu aircraftMenu;
	LaatSpace aircraftTarget;
	bool aircraftLightsSubmenu;
	readonly List<LaatMenuEntry> menuEntries = new();
	bool MenuOpen => aircraftMenu.IsValid();
	internal bool InCockpit => pawn.Aircraft.IsValid() && pawn.StationId <= LaatSpace.Copilot &&
		FirstPerson && !freeLook && Watching == 0 && !(pawn.Aircraft.Gunner( pawn.StationId ) && Input.Down( "Attack2" ) && !MenuOpen);
	int mode;
	bool jump;
	Occupancy previous;
	bool wasInBay;
	Rotation previousHeading;
	public bool FirstPerson => mode == 2;
	bool shoulderView;
	float warehouseBlend, inventoryBlend;
	Vector3 warehouseCenter;
	public bool HideBody => pawn.Aircraft.IsValid() && !pawn.InBay ? FirstPerson : offset.x < 22 && warehouseBlend < 0.18f && inventoryBlend < 0.18f;

	protected override void OnStart()
	{
		pawn = GetComponent<CharacterMovement>();
		ResetView();
	}

	void ResetView()
	{
		freeLook = false;
		orbitOffset = default;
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
		bool lights = pawn.Aircraft.IsValid() && pawn.StationId <= LaatSpace.Copilot && Input.Keyboard.Pressed( "L" );
		bool rear = Input.Keyboard.Pressed( "H" );
		bool door = rear || Input.Keyboard.Pressed( "F" );
		if ( (!tab && !use && !door && !lights) || Watching != 0 || debug.IsValid() || pawn.Life != Life.Alive || pawn.Unconscious || pawn.DatapadOpen || staff.IsValid()
			|| (administration.IsValid() && administration.Open) ) return;
		if ( lights ) { pawn.UseAircraft( -3 ); return; }
		if ( (use || door) && (pawn.Aircraft.IsValid() || pawn.Seat == Occupancy.OnFoot && pawn.NearbyAircraft().IsValid()) )
		{
			pawn.UseAircraft( rear ? -2 : door ? -1 : pawn.Aircraft.IsValid() ? 0 : Input.Down( "Run" ) ? LaatSpace.Pilot :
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
	MouseVisibility? priorCursor;
	void UpdateCursor( bool show )
	{
		// The character selector can leave a visible cursor on the first gameplay frame.
		priorCursor ??= Mouse.Visibility;
		var desired = show ? MouseVisibility.Visible : MouseVisibility.Hidden;
		if ( Mouse.Visibility != desired ) Mouse.Visibility = desired;
	}

	bool InteractPressed() => Input.ActionNames.Contains( "Interact" )
		? Input.Pressed( "Interact" ) : Input.Keyboard.Pressed( "G" );

	bool InteractDown() => Input.ActionNames.Contains( "Interact" )
		? Input.Down( "Interact" ) : Input.Keyboard.Down( "G" );

	bool AircraftMenuBlocked() => Watching != 0 || debug.IsValid() || pawn.Life != Life.Alive || pawn.Unconscious || pawn.DatapadOpen
		|| inventory.IsValid() || staff.IsValid() || (administration.IsValid() && administration.Open)
		|| (chat.IsValid() && chat.Open);

	LaatSpace TargetedAircraft()
	{
		if ( pawn.Aircraft.IsValid() ) return pawn.Aircraft;
		var rotation = view.ToRotation();
		var presentation = GetComponent<CharacterPresentation>();
		float stance = presentation.IsValid() ? presentation.Stance : 0;
		var eye = pawn.WorldPosition + Vector3.Up * (64 - 22 * stance);
		if ( pawn.Life != Life.Alive ) eye = pawn.WorldPosition + Vector3.Up * 22;
		else if ( pawn.Duck )
		{
			var low = pawn.WorldPosition + Vector3.Up * 42;
			eye = Scene.Trace.Sphere( 4, low, eye ).IgnoreGameObjectHierarchy( GameObject ).Run().EndPosition;
		}
		return pawn.AircraftFromView( eye, rotation, offset );
	}

	void OpenAircraftMenu( LaatSpace target )
	{
		if ( aircraftMenu.IsValid() ) return;
		aircraftLightsSubmenu = false;
		aircraftTarget = target;
		var ui = new GameObject( false, "LAAT context menu" );
		ui.NetworkMode = NetworkMode.Never;
		ui.Components.Create<ScreenPanel>().ZIndex = 125;
		aircraftMenu = ui.Components.Create<LaatContextMenu>();
		UpdateCursor( false );
		beforeWheel = Mouse.Visibility;
		Mouse.Visibility = MouseVisibility.Hidden;
		ui.Enabled = true;
		jump = false;
		RefreshAircraftMenu();
	}

	MouseVisibility beforeWheel;
	bool consumeWheelClick;

	void CloseAircraftMenu()
	{
		aircraftLightsSubmenu = false;
		aircraftTarget = null;
		if ( aircraftMenu.IsValid() )
		{
			Mouse.Visibility = beforeWheel;
			aircraftMenu.GameObject.Destroy();
		}
		aircraftMenu = null;
	}

	void RefreshAircraftMenu()
	{
		if ( !aircraftMenu.IsValid() ) return;
		if ( AircraftMenuBlocked() || !pawn.HasAircraftMenuContextFor( aircraftTarget ) )
		{
			CloseAircraftMenu();
			return;
		}
		menuEntries.Clear();
		pawn.BuildAircraftMenuFor( menuEntries, aircraftLightsSubmenu, aircraftTarget );
		if ( menuEntries.Count == 0 && aircraftLightsSubmenu )
		{
			aircraftLightsSubmenu = false;
			pawn.BuildAircraftMenuFor( menuEntries, false, aircraftTarget );
		}
		if ( menuEntries.Count == 0 )
		{
			CloseAircraftMenu();
			return;
		}
		var ship = pawn.Aircraft.IsValid() ? pawn.Aircraft : aircraftTarget;
		if ( aircraftMenu.Submenu != aircraftLightsSubmenu || aircraftMenu.Entries.Length != menuEntries.Count )
			aircraftMenu.ResetSelection();
		aircraftMenu.Entries = menuEntries.ToArray();
		aircraftMenu.Submenu = aircraftLightsSubmenu;
		aircraftMenu.Title = "LAAT / i";
		aircraftMenu.Subtitle = pawn.Aircraft.IsValid()
			? pawn.StationId == LaatSpace.Pilot ? "Пилот" : pawn.StationId == LaatSpace.Copilot ? "Второй пилот" : $"Десант {Math.Max( 0, pawn.StationId - 2 ):00}"
			: ship.IsValid() && ship.Parked ? "На земле" : "Низкое зависание";
	}

	void ChooseAircraftMenu( LaatMenuAction action )
	{
		if ( !pawn.IsValid() || !aircraftMenu.IsValid() ) return;
		if ( action == LaatMenuAction.CabinMenu )
		{
			aircraftLightsSubmenu = true;
			RefreshAircraftMenu();
			return;
		}
		if ( ToAircraftAction( action ) is { } requested )
		{
			pawn.UseAircraftAction( requested, aircraftTarget );
			CloseAircraftMenu();
		}
	}

	bool UpdateAircraftMenu()
	{
		if ( aircraftMenu.IsValid() )
		{
			if ( !InteractDown() )
			{
				consumeWheelClick |= Input.Down( "Attack1" );
				CloseAircraftMenu();
				UpdateCursor( false );
				return true;
			}
			RefreshAircraftMenu();
			if ( !aircraftMenu.IsValid() )
			{
				UpdateCursor( false );
				return false;
			}
			if ( Input.EscapePressed || Input.Keyboard.Pressed( "ESCAPE" ) )
			{
				Input.EscapePressed = false;
				if ( aircraftLightsSubmenu ) { aircraftLightsSubmenu = false; return true; }
				CloseAircraftMenu();
				return false;
			}
			if ( Input.Pressed( "Attack2" ) )
			{
				if ( aircraftLightsSubmenu ) aircraftLightsSubmenu = false;
				else CloseAircraftMenu();
				return true;
			}
			aircraftMenu.MoveSelection( Mouse.Delta );
			if ( Input.Pressed( "Attack1" ) )
			{
				consumeWheelClick = true;
				if ( aircraftMenu.Selected < 0 ) CloseAircraftMenu();
				else ChooseAircraftMenu( menuEntries[aircraftMenu.Selected].Action );
			}
			jump = false;
			return true;
		}
		if ( !InteractPressed() || !InteractDown() || AircraftMenuBlocked() ) return false;
		var target = TargetedAircraft();
		if ( !pawn.HasAircraftMenuContextFor( target ) ) return false;
		menuEntries.Clear();
		pawn.BuildAircraftMenuFor( menuEntries, false, target );
		if ( menuEntries.Count == 0 ) return false;
		OpenAircraftMenu( target );
		jump = false;
		return true;
	}

	protected override void OnDisabled()
	{
		if ( chat.IsValid() ) chat.Close();
		CloseStats();
		CloseAircraftMenu();
		if ( inventory.IsValid() ) inventory.GameObject.Destroy();
		if ( staff.IsValid() ) staff.GameObject.Destroy();
		if ( priorCursor.HasValue ) Mouse.Visibility = priorCursor.Value;
		priorCursor = null;
		if ( instruments.IsValid() ) instruments.GameObject.Destroy();
		if ( hud.IsValid() ) hud.GameObject.Destroy();
		if ( administration.IsValid() ) administration.GameObject.Destroy();
	}

	protected override void OnUpdate()
	{
		if ( debug.IsValid() && (!pawn.Local || Networking.IsActive) ) CloseStats();
		if ( !pawn.Local )
		{
			if ( aircraftMenu.IsValid() ) CloseAircraftMenu();
			return;
		}
		shoulderView = false;
		if ( !chat.IsValid() ) chat = CharacterLab.LocalChat();
		if ( !aircraftMenu.IsValid() && chat.IsValid() && !debug.IsValid() && !inventory.IsValid() && !staff.IsValid()
			&& !(administration.IsValid() && administration.Open) && chat.HandleInput() )
		{
			UpdateCursor( true );
			jump = false;
			return;
		}
		if ( !inventory.IsValid() && !staff.IsValid() && !aircraftMenu.IsValid() && Game.IsEditor && Input.Keyboard.Pressed( "K" ) ) ToggleStats();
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
		if ( !Input.Down( "Attack1" ) ) consumeWheelClick = false;
		if ( UpdateAircraftMenu() ) return;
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
		if ( previous != pawn.Seat || wasInBay != pawn.InBay )
		{
			if ( !pawn.InBay && !wasInBay ) ResetView();
			previous = pawn.Seat;
			wasInBay = pawn.InBay;
			if ( pawn.InBay ) previousHeading = pawn.Aircraft.WorldRotation;
			else if ( pawn.Aircraft.IsValid() )
			{
				previousHeading = pawn.Aircraft.RiderRotation( pawn.StationId );
				view = previousHeading.Angles().WithRoll( 0 );
			}
			jump = false;
		}
		if ( Watching == 0 && !pawn.DatapadOpen && !pawn.Carrying && (pawn.Seat == Occupancy.OnFoot || pawn.FreeInBay) )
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
			var heading = pawn.InBay ? pawn.Aircraft.WorldRotation : pawn.Aircraft.RiderRotation( pawn.StationId );
			if ( !pawn.HasControls ) view = (heading * previousHeading.Inverse * view.ToRotation()).Angles();
			previousHeading = heading;
		}
		// Only view is sent to the server for steering and cannon aim.
		freeLook = pawn.HasControls && (Input.ActionNames.Contains( "AircraftFreeLook" )
			? Input.Down( "AircraftFreeLook" ) : Input.Keyboard.Down( "mouse3" ));
		if ( freeLook )
		{
			var orbitView = (view + orbitOffset + Input.AnalogLook).Normal;
			orbitView.pitch = Math.Clamp( orbitView.pitch, -85, 85 );
			orbitOffset = (orbitView - view).Normal;
		}
		else
		{
			view = (view + Input.AnalogLook).Normal;
			if ( !pawn.HasControls || FirstPerson || Input.Down( "Attack2" ) ) orbitOffset = default;
			else
			{
				float decay = MathF.Exp( -15 * Time.Delta );
				orbitOffset.yaw *= decay;
				orbitOffset.pitch *= decay;
			}
		}
		view.pitch = Math.Clamp( view.pitch, -85, 85 );
		view.roll = 0;
		if ( pawn.Life == Life.Alive && Input.Pressed( "View" ) ) Cycle();
		bool aiming = pawn.Life == Life.Alive && Input.Down( "Attack2" );
		var gun = GetComponent<CharacterPresentation>();
		shoulderView = gun.Weapon != CloneWeapon.None && pawn.CanUseWeapon && !pawn.DatapadOpen &&
			(aiming || gun.Shooting && !pawn.Reloading);
		var next = pawn.Seat == Occupancy.Seated && !pawn.InBay ? new Vector2( 240, 0 ) : FirstPerson ? Vector2.Zero : aiming ? new Vector2( AimDistance, shoulderView ? 36 : 20 ) :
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
		if ( chat.IsValid() && chat.Open || aircraftMenu.IsValid() || Watching != 0 || inventory.IsValid() || staff.IsValid() || debug.IsValid() || (administration.IsValid() && administration.Open) )
		{
			// The host validates the selected vehicle from the same camera while G is held.
			pawn.Send( Vector3.Zero, view, 0, aircraftMenu.IsValid() ? offset : default );
			return;
		}
		var move = Input.AnalogMove.WithZ( 0 );
		int flags = (!consumeWheelClick && Input.Down( "Attack1" ) ? Trigger : 0) | (Input.Down( "Run" ) ? Run : 0) |
			(Input.Down( "Duck" ) ? Crouch : 0) | (Input.Down( "Attack2" ) ? AimButton : 0) | (jump ? Jump : 0) | (Input.Down( "Jump" ) ? Ascend : 0);
		pawn.Send( move.Length > 1 ? move.Normal : move, view, flags, offset );
		jump = false;
	}

	void UpdateInstruments()
	{
		bool visible = InCockpit && hud.IsValid() && hud.GameObject.Enabled;
		if ( hud.IsValid() ) hud.InCockpit = visible;
		if ( !visible )
		{
			if ( instruments.IsValid() ) instruments.GameObject.Enabled = false;
			return;
		}

		if ( !instruments.IsValid() )
		{
			var panel = new GameObject( false, "LAAT cockpit instruments" );
			panel.NetworkMode = NetworkMode.Never;
			var display = panel.Components.Create<WorldPanel>();
			display.PanelSize = new Vector2( 960, 208 );
			display.Lighting = false;
			display.InteractionRange = 0;
			instruments = panel.Components.Create<LaatInstruments>();
		}
		var ship = pawn.Aircraft;
		instruments.Ship = ship;
		// The eye is fixed to the seat. The glass banks with the hull, independently of aim.
		instruments.WorldPosition = Scene.Camera.WorldPosition + ship.WorldRotation * new Vector3( 18, 0, -3.55f );
		instruments.WorldRotation = ship.WorldRotation * new Angles( -11, 180, 0 ).ToRotation();
		instruments.WorldScale = Vector3.One * .21f;
		instruments.GameObject.Enabled = true;
	}

	protected override void OnPreRender()
	{
		if ( !pawn.Local || !Scene.Camera.IsValid() ) return;
		if ( !pawn.Aircraft.IsValid() || pawn.InBay || Watching != 0 ) UpdateInstruments();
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
		if ( pawn.Aircraft.IsValid() && !pawn.InBay )
		{
			var look = (view + orbitOffset).Normal;
			look.pitch = Math.Clamp( look.pitch, -85, 85 );
			pawn.Aircraft.ViewWithInput( Scene.Camera, pawn.StationId, look, freeLook && FirstPerson ? 0 : mode, freeLook, !aircraftMenu.IsValid() );
			UpdateInstruments();
			if ( hud.IsValid() ) hud.AimSight( Scene.Camera );
			GetComponent<CharacterPresentation>()?.PresentViewmodel( Scene.Camera, false );
			return;
		}
		var rotation = view.ToRotation();
		var feet = pawn.InBay ? pawn.Aircraft.Point( pawn.DeckPosition ) : WorldPosition;
		var up = pawn.InBay ? pawn.Aircraft.WorldRotation.Up : Vector3.Up;
		var eye = feet + up * (64 - 22 * GetComponent<CharacterPresentation>().Stance);
		if ( pawn.Life != Life.Alive ) eye = WorldPosition + Vector3.Up * 22;
		else if ( pawn.Duck )
		{
			var low = feet + up * 42;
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
