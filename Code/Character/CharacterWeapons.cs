using System;
using System.Collections.Generic;
using System.Linq;
using Roleplay.Units;

namespace Roleplay;

public sealed partial class CharacterLab
{
	internal readonly Dictionary<Guid, int> Charges = new();
	internal Bag Loadout( Guid id ) => stock.Current.Read( id );

	void IssueWeapons( Guid id )
	{
		var inventory = Loadout( id );
		if ( inventory.WeaponsIssued ) return;
		try
		{
			units.ChangeBag( id, inventory.Revision, (_, bag) =>
			{
				foreach ( var key in new[] { "dc15s", "z6" } )
				{
					var gun = new Item( Guid.NewGuid(), key, 1, new( Pocket.Grid ) );
					var slot = Enumerable.Range( 0, Items.QuickSlots ).Select( n => new Place( Pocket.Quick, n ) )
						.FirstOrDefault( p => bag.Fits( gun, p, false ) );
					bag.Receive( gun, slot );
					bag.Receive( new( Guid.NewGuid(), key + "_cell", 4, new( Pocket.Grid ) ) );
				}
				bag.WeaponsIssued = true;
			} );
		}
		catch ( UnitError e ) when ( e.Message == "NoSpace" ) { Log.Warning( "Нет места для тестового оружия" ); }
	}

	internal bool ConsumeCell( CharacterMovement pawn, Item gun )
	{
		var id = pawn.CharacterId;
		try
		{
			units.ChangeBag( id, Loadout( id ).Revision, (_, bag) =>
			{
				var cell = bag.Visible().FirstOrDefault( i => i.Type == gun.Type + "_cell" && i.Count > 0 );
				if ( cell == null || !bag.List.Any( i => i.Id == gun.Id && i.At == gun.At ) )
					throw new UnitError( "ItemNotFound" );
				bag.Remove( cell );
				if ( cell.Count > 1 ) bag.Receive( cell with { Count = cell.Count - 1 }, cell.At );
			} );
			ApplyBag( pawn, Loadout( id ) );
			return true;
		}
		catch ( UnitError error ) { Log.Warning( error.Message ); return false; }
	}
}

public sealed partial class CharacterMovement
{
	internal CharacterLab Armory;
	Guid equipped;
	long inventoryRevision;
	float cooldown, spin, raised, loading;
	bool combatReady;
	[Sync( SyncFlags.FromHost )] public int Rounds { get; private set; }
	[Sync( SyncFlags.FromHost )] public int Cells { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Reloading { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool SpinningHeavy { get; private set; }
	bool GunRaised => raised > 0;
	bool HasWeapon => equipped != default;
	bool HeavyGun { get; set; }

	internal void SelectGun( int slot )
	{
		if ( CharacterLab.Authority ) HandleGun( Connection.Local, slot );
		else RequestGun( slot );
	}

	[Rpc.Host]
	void RequestGun( int slot ) => HandleGun( Rpc.Caller, slot );

	void HandleGun( Connection caller, int slot )
	{
		if ( !CharacterLab.Authority || caller == null || caller != peer || !Armory.IsValid() ||
			!CanReadDatapad || DatapadOpen || !simulation.Body.CanFight || slot < -1 || slot >= Items.QuickSlots ) return;
		var bag = Armory.Loadout( CharacterId );
		if ( slot == -1 )
		{
			if ( equipped != default && bag.List.Any( i => i.Id == equipped && i.At.Area == Pocket.Quick ) ) BeginReload( GetComponent<CharacterPresentation>() );
			return;
		}
		var gun = bag.List.FirstOrDefault( i => i.At.Area == Pocket.Quick && i.At.X == slot );
		if ( gun?.Type is not ("dc15s" or "z6") ) return;
		SetGun( gun.Id == equipped ? null : gun );
	}

	internal void ToggleWeaponSafe()
	{
		if ( CharacterLab.Authority ) HandleWeaponSafe( Connection.Local );
		else RequestWeaponSafe();
	}

	[Rpc.Host]
	void RequestWeaponSafe() => HandleWeaponSafe( Rpc.Caller );

	void HandleWeaponSafe( Connection caller )
	{
		if ( !CharacterLab.Authority || caller == null || caller != peer ||
			!CanReadDatapad || DatapadOpen || !simulation.Body.CanFight ) return;
		var visual = GetComponent<CharacterPresentation>();
		if ( !visual.IsValid() || visual.Weapon == CloneWeapon.None ) return;
		combatReady = !combatReady;
		visual.SetWeaponSafe( !combatReady && !GunRaised && Combat != Combat.Aiming && !Reloading );
	}

	internal void SetCombatReady( bool ready )
	{
		if ( CharacterLab.Authority ) combatReady = ready;
	}

	void SetGun( Item gun )
	{
		equipped = gun?.Id ?? default;
		HeavyGun = gun?.Type == "z6";
		spin = raised = loading = 0;
		combatReady = false;
		Reloading = false;
		SpinningHeavy = false;
		var visual = GetComponent<CharacterPresentation>();
		visual.Equip( gun?.Type switch { "dc15s" => CloneWeapon.DC15S, "z6" => CloneWeapon.Z6, _ => CloneWeapon.None } );
		visual.SetWeaponSafe( true );
		Rounds = Armory.Charges.GetValueOrDefault( equipped );
		Cells = gun == null ? 0 : Reserve( gun );
		if ( gun != null && Rounds == 0 ) BeginReload( visual );
	}

	int Reserve( Item gun )
	{
		var bag = Armory.Loadout( CharacterId );
		inventoryRevision = bag.Revision;
		string key = gun.Type + "_cell";
		return bag.Visible().Where( i => i.Type == key ).Sum( i => i.Count );
	}

	void BeginReload( CharacterPresentation visual )
	{
		if ( Reloading || Cells == 0 || Rounds >= (HeavyGun ? 120 : 40) ) return;
		loading = HeavyGun ? 2.7f : 2.4f;
		Reloading = true;
		spin = 0;
		visual.SetWeaponSafe( false );
		visual.GunAction( true );
	}

	void UpdateGun( bool allowed, float dt )
	{
		cooldown = Math.Max( 0, cooldown - dt );
		if ( equipped == default ) return;
		var inventory = Armory.Loadout( CharacterId );
		var gun = inventory.List.FirstOrDefault( i => i.Id == equipped && i.At.Area == Pocket.Quick );
		if ( gun == null || !simulation.Body.Alive ) { SetGun( null ); return; }
		var visual = GetComponent<CharacterPresentation>();
		if ( inventory.Revision != inventoryRevision ) Cells = Reserve( gun );
		raised = Math.Max( 0, raised - dt );
		if ( !allowed )
		{
			Reloading = false;
			SpinningHeavy = false;
			spin = raised = 0;
			visual.SetWeaponSafe( true );
			return;
		}
		if ( Reloading )
		{
			SpinningHeavy = false;
			if ( (loading -= dt) > 0 ) return;
			Reloading = false;
			if ( Cells > 0 && Armory.ConsumeCell( this, gun ) )
			{
				Rounds = Armory.Charges[equipped] = HeavyGun ? 120 : 40;
				Cells--;
			}
		}
		bool heavySprint = HeavyGun && (Sprinting || Velocity.WithZ( 0 ).Length >= 105f);
		bool trigger = (buttons & Trigger) != 0 && Rounds > 0 && !heavySprint;
		SpinningHeavy = HeavyGun && trigger;
		if ( heavySprint ) raised = 0;
		spin = trigger ? spin + dt : 0;
		if ( trigger ) raised = .45f;
		visual.SetWeaponSafe( !combatReady && !GunRaised && Combat != Combat.Aiming );
		if ( !trigger || cooldown > 0 || sprintToFire > 0f || (HeavyGun && spin < .4f) ) return;
		cooldown = HeavyGun ? .065f : .115f;
		Armory.Charges[equipped] = --Rounds;
		visual.GunAction( false );
		var rotation = Aim.ToRotation();
		var forward = rotation.Forward;
		var eye = ShotOrigin;
		if ( cameraOffset.y > 0 )
		{
			// Find the point under the screen centre, then check the line of fire from the pawn.
			var desired = ShotOrigin - forward * cameraOffset.x + rotation.Right * cameraOffset.y;
			var camera = Scene.Trace.Sphere( 5, ShotOrigin, desired ).IgnoreGameObjectHierarchy( GameObject ).Run();
			eye = camera.StartedSolid ? ShotOrigin : camera.EndPosition;
		}
		var target = ShotEnd( eye, forward, out _, out _, out _ );
		// Headless hosts have no animated renderer. Keep the simulated barrel below eye level.
		var muzzle = visual.Muzzle() ?? ShotOrigin + forward * (HeavyGun ? 35 : 30)
			+ rotation.Right * 6 + Vector3.Down * (HeavyGun ? 14 : 6);
		var reach = muzzle - ShotOrigin;
		var end = ShotEnd( ShotOrigin, reach.Normal, out var victim, out var hit, out var hitNormal, reach.Length );
		if ( hit ) muzzle = end;
		else
		{
			var delta = target - muzzle;
			end = ShotEnd( muzzle, delta.Dot( forward ) > 0 ? delta.Normal : forward, out victim, out hit, out hitNormal );
		}
		if ( victim.IsValid() )
		{
			float height = (end.z - victim.WorldPosition.z) / victim.BodyHeight;
			var site = height > .82f ? Zone.Head : height < .42f ? Zone.Leg : Zone.Chest;
			victim.simulation?.Confirm( Guid.NewGuid(), LabAction.Hit, site, (HeavyGun ? 15 : 24) * (site == Zone.Head ? 2 : 1) );
		}
		Tracer( muzzle, end, hit, hitNormal, victim.IsValid() );
	}

	Vector3 ShotOrigin => WorldPosition + Vector3.Up * (Duck ? 42 : 64);
	float BodyHeight => Life == Life.Incapacitated ? 34 : Duck ? 48 : 72;

	Vector3 ShotEnd( Vector3 origin, Vector3 forward, out CharacterMovement victim, out bool contact, out Vector3 normal, float range = 12000 )
	{
		var wall = Scene.Trace.Ray( origin, origin + forward * range ).IgnoreGameObjectHierarchy( GameObject ).Run();
		victim = wall.GameObject.IsValid() ? wall.GameObject.GetComponentInParent<CharacterMovement>() : null;
		float distance = wall.Hit ? wall.Distance : range;
		normal = wall.Hit ? wall.Normal : -forward;
		// CharacterController has no query collider. Limit body hits to the visible segment.
		var ray = new Ray( origin, forward );
		foreach ( var other in Scene.GetAllComponents<CharacterMovement>() )
		{
			if ( other == this || other.Invisible || other.Life is Life.Dead or Life.Respawning ) continue;
			var pos = other.WorldPosition;
			var bounds = new BBox( pos + new Vector3( -13, -13, 0 ), pos + new Vector3( 13, 13, other.BodyHeight ) );
			if ( !bounds.Trace( ray, distance, out float hit ) || hit < 0 || hit >= distance ) continue;
			distance = hit;
			victim = other;
			normal = -forward;
		}
		contact = wall.Hit || victim.IsValid();
		return origin + forward * distance;
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	void Tracer( Vector3 origin, Vector3 end, bool hit, Vector3 normal, bool struckCharacter )
	{
		if ( Application.IsDedicatedServer ) return;
		GetComponent<CharacterPresentation>().PendingShot = (origin, end, hit, normal, struckCharacter);
	}
}
