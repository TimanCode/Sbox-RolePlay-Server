using System;
using Roleplay.Units;

namespace Roleplay;

internal record BagRequest( string Action, Guid Id = default, Place To = null, int Count = 0,
	long Revision = 0, Guid Warehouse = default, long StockRevision = 0, string Unit = null, bool Inspect = false, bool Hand = false );
internal record BagView( Bag Bag, Guid Warehouse, Bag Stock, Item[] Nearby, string Message, bool Automatic = false,
	string Unit = null, string Title = null, bool Manage = false, long Capacity = 0, bool Inspect = false, string[] Journal = null, int Offset = 0, bool Carry = false );

public sealed partial class CharacterLab
{
	[Property] public bool SampleStock { get; set; } = true;
	InventoryStore stock;
	readonly Dictionary<Guid, GameObject> parcels = new();
	internal event Action<BagView> InventoryChanged;

	bool AtWarehouse( Actor actor, string unit ) => sessions.Values.Any( s => s.Character == actor.Character && Current( s )
		&& s.Pawn.IsValid() && s.Pawn.Life == Life.Alive && !s.Pawn.Unconscious
		&& !s.Pawn.DatapadOpen && Scene.GetAllComponents<UnitWarehouse>().Any( w => w.UnitId == unit && w.InReach( s.Pawn ) ) );

	static void ApplyBag( CharacterMovement pawn, Bag bag )
	{
		pawn.Carrying = bag.Hand != null;
		pawn.Overloaded = pawn.Carrying || bag.Mass() > Items.Capacity || bag.PackMass() > Items.PackCapacity;
		pawn.InventoryOutfit = bag.WornGarments();
	}

	void BindInventory( Session session )
	{
		if ( stock == null || units == null || session.Guest ) return;
		var pawn = session.Pawn;
		var id = session.Character;
		pawn.Armory = this;
		if ( SampleStock && !Application.IsDedicatedServer && !stock.Current.Bags.ContainsKey( id ) )
		{
			units.ChangeBag( id, 0, (_, bag) =>
			{
				foreach ( var item in Items.SampleArmor() )
					if ( item.Type is "standard_helmet" or "standard_chest" or "standard_legs" ) bag.Receive( item );
				bag.Receive( new( Guid.NewGuid(), "pack", 1, new( Pocket.Grid ), new() ) );
			} );
		}
		ApplyBag( pawn, stock.Current.Read( id ) );
		pawn.Died = () =>
		{
			var bag = stock.Current.Read( id );
			if ( !bag.List.Any( i => i.QuickSlot().HasValue ) ) return;
			try
			{
				units.ChangeBag( id, bag.Revision, (data, current) =>
				{
					foreach ( var i in current.List.Where( i => i.QuickSlot().HasValue ).ToArray() )
						data.DropItem( current, i, FloorSpot( pawn, i.QuickSlot().Value ) );
				} );
				ApplyBag( pawn, stock.Current.Read( id ) );
				UpdateParcels();
			}
			catch ( Exception error ) { Log.Error( error ); }
		};
	}

	Spot FloorSpot( CharacterMovement pawn, int index )
	{
		var start = pawn.WorldPosition + Vector3.Up * 30;
		var end = start + Rotation.FromYaw( pawn.Aim.yaw + index * 72 ).Forward * 34;
		var path = Scene.Trace.Sphere( 5, start, end ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		var floor = Scene.Trace.Ray( path.EndPosition, path.EndPosition - Vector3.Up * 80 )
			.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		var p = floor.Hit ? floor.EndPosition : pawn.WorldPosition;
		return new( p.x, p.y, p.z );
	}

	void UpdateParcels()
	{
		foreach ( var id in parcels.Keys.Where( id => !stock.Current.Ground.ContainsKey( id ) ).ToArray() )
		{
			if ( parcels[id].IsValid() ) parcels[id].Destroy();
			parcels.Remove( id );
		}
		foreach ( var (id, drop) in stock.Current.Ground )
		{
			if ( parcels.ContainsKey( id ) ) continue;
			var p = drop.Position;
			var go = new GameObject( false, drop.Item.Info().Name );
			go.WorldPosition = new Vector3( p.X, p.Y, p.Z + 4 );
			go.WorldScale = new Vector3( 0.3f, 0.23f, 0.16f );
			var renderer = go.Components.Create<ModelRenderer>();
			if ( CloneWeaponCatalog.FindGun( drop.Item.Type ) is { } gun )
			{
				var entry = CloneWeaponCatalog.Get( gun.Id );
				renderer.Model = Model.Load( entry.Path );
				var bounds = renderer.Model.Bounds;
				go.WorldScale = Vector3.One;
				go.WorldRotation = Rotation.FromRoll( 90 ) * entry.ModelRotation;
				float thickness = entry.Legacy ? bounds.Size.x : bounds.Size.y;
				go.WorldPosition = new Vector3( p.X, p.Y, p.Z + thickness * .5f ) - go.WorldRotation * bounds.Center;
				if ( entry.Dual )
				{
					go.WorldPosition -= Vector3.Left * 4;
					var second = new GameObject( go, true, "DC-17" );
					second.WorldPosition = go.WorldPosition + Vector3.Left * 8;
					second.WorldRotation = go.WorldRotation;
					second.Components.Create<ModelRenderer>().Model = renderer.Model;
				}
			}
			else if ( drop.Item.Info().Kind == ItemKind.Ammo )
			{
				renderer.Model = Model.Load( "models/weapons/attachments/mag_standard_cell/mag_standard_cell.vmdl" );
				go.WorldScale = Vector3.One * 2;
				var bounds = renderer.Model.Bounds;
				go.WorldPosition = new Vector3( p.X, p.Y, p.Z + bounds.Size.z ) - bounds.Center * 2;
			}
			else
			{
				renderer.Model = Model.Cube;
				renderer.Tint = new Color( 0.85f, 0.52f, 0.17f );
			}
			go.Components.Create<GroundParcel>().ItemId = id;
			go.Enabled = true;
			if ( Networking.IsActive ) go.NetworkSpawn();
			parcels[id] = go;
		}
	}

	internal void InventoryAction( BagRequest request )
	{
		if ( Authority ) HandleBag( Connection.Local, request );
		else if ( request.Action == "nearby" ) AskNearby();
		else AskBag( Json.Serialize( request ) );
	}

	[Rpc.Host]
	void AskNearby() => HandleBag( Rpc.Caller, new( "nearby" ) );

	[Rpc.Host]
	void AskBag( string raw )
	{
		if ( raw == null || raw.Length > 1024 ) return;
		BagRequest request;
		try { request = Json.Deserialize<BagRequest>( raw ); }
		catch { return; }
		HandleBag( Rpc.Caller, request );
	}

	void HandleBag( Connection peer, BagRequest request )
	{
		if ( !Authority || stock == null || units == null || request == null || ResolveUnitActor( peer ) is not { } actor ) return;
		var session = sessions[peer];
		var pawn = session.Pawn;
		if ( !pawn.IsValid() || pawn.Life != Life.Alive || pawn.Unconscious ) return;
		bool automatic = request.Action == "nearby";
		if ( automatic || request.Action is "read" or "stock" or "factory.read" )
		{
			if ( RealTime.NowDouble < session.NextNearby ) return;
			session.NextNearby = RealTime.NowDouble + 0.25;
		}
		else
		{
			if ( RealTime.NowDouble < session.NextInventory ) return;
			session.NextInventory = RealTime.NowDouble + 0.06;
		}
		if ( pawn.Seat != Occupancy.OnFoot ) return;
		if ( request.Action?.StartsWith( "factory.", StringComparison.Ordinal ) == true )
		{
			Produce( peer, actor, pawn, request );
			return;
		}
		bool Near( Spot point )
		{
			var end = new Vector3( point.X, point.Y, point.Z + 5 );
			return pawn.WorldPosition.Distance( end ) < 100 && !Scene.Trace.Ray( pawn.WorldPosition + Vector3.Up * 36, end )
				.IgnoreGameObjectHierarchy( pawn.GameObject ).Run().Hit;
		}
		var id = actor.Character;
		var unit = request.Action is "stock" or "journal" or "deposit" or "withdraw" ? request.Unit : null;
		var desk = unit == null ? Guid.Empty : units.Warehouse( actor, unit );
		if ( request.Action == "stock" && desk != default && request.Warehouse == desk &&
			request.StockRevision == stock.Current.Read( desk ).Revision && request.Revision == stock.Current.Read( id ).Revision &&
			request.Count == (units.CanManage( actor, unit ) ? 1 : 0) && request.Inspect == units.CanInspect( actor ) &&
			request.Hand == units.CanCarry( actor, unit ) ) return;
		string message = null;
		try
		{
			switch ( request.Action )
			{
				case "unload":
					var unload = units.Unload( actor, request.Unit );
					if ( unload.Code != "OK" ) throw new UnitError( unload.Code );
					break;
				case "journal":
					if ( desk == default || !units.CanInspect( actor ) || request.Count < 0 ) return;
					break;
				case "stock":
				case "nearby": break;
				case "read":
					var saved = stock.Current.Read( id );
					if ( saved.List.Any( i => i.At.Area == Pocket.Quick ) )
						units.ChangeBag( id, saved.Revision, (_, inventory) => inventory.RestoreShortcuts() );
					break;
				case "deposit":
				case "withdraw":
					if ( request.Count <= 0 ) throw new UnitError( "InvalidQuantity" );
					if ( desk == default || request.Warehouse != desk ) throw new UnitError( "InvalidTerminal" );
					bool deposit = request.Action == "deposit";
					var result = units.Execute( actor, new( Guid.NewGuid(), deposit ? Units.Operation.Deposit : Units.Operation.Withdraw,
						request.Id, Value: request.Hand ? "hand" : null, Terminal: desk, Delta: request.Count, SourceRevision: deposit ? request.Revision : request.StockRevision,
						DestinationRevision: deposit ? request.StockRevision : request.Revision, Destination: request.To ) );
					if ( result.Code != "OK" ) throw new UnitError( result.Code );
					break;
				case "move":
				case "unequip":
				case "drop":
				case "take":
					units.ChangeBag( id, request.Revision, (data, bag) =>
					{
						if ( request.Action == "take" ) data.Take( bag, request.Id, Near, request.To );
						else if ( request.Action == "unequip" ) bag.Unequip( request.Id );
						else if ( request.Action == "drop" ) data.DropItem( bag, bag.Find( request.Id ), FloorSpot( pawn, 0 ) );
						else if ( request.To != null ) bag.Move( request.Id, request.To, request.Count );
						else throw new UnitError( "InvalidTarget" );
						bag.RestoreShortcuts();
					} );
					UpdateParcels();
					break;
				default: return;
			}
		}
		catch ( UnitError e )
		{
			message = e.Message switch
			{
				"HandsFull" => "Сначала разгрузите ящик",
				"NoSpace" => "Предмет не помещается",
				"Stale" or "ItemNotFound" => "Содержимое изменилось. Повторите действие",
				"PermissionDenied" => "Нет полномочий или операция выполняется слишком часто",
				"InvalidQuantity" => "Проверьте количество предметов",
				"OverCapacity" => "Склад заполнен",
				"Equipped" => "Сначала снимите предмет",
				"OutOfRange" or "InvalidTerminal" => "Слишком далеко",
				_ => "Операция недоступна · " + e.Message
			};
		}
		var current = stock.Current;
		if ( request.Action == "unload" )
		{
			ApplyBag( pawn, current.Read( id ) );
			using ( Rpc.FilterInclude( peer ) ) pawn.UnloadNotice( message ?? "Ящик сдан на склад" );
			return;
		}
		if ( automatic && current.Ground.Count == 0 && session.NearbyIds.Length == 0 ) return;
		var nearby = current.Ground.Values.Where( d => Near( d.Position ) ).Take( Items.Columns * Items.GroundRows )
			.Select( d => d.Item ).ToArray();
		if ( automatic && session.NearbyIds.SequenceEqual( nearby.Select( i => i.Id ) ) ) return;
		session.NearbyIds = nearby.Select( i => i.Id ).ToArray();
		if ( automatic )
		{
			if ( peer == Connection.Local ) UpdateNearby( nearby );
			else using ( Rpc.FilterInclude( peer ) ) ShowNearby( Json.Serialize( nearby ) );
			return;
		}
		var bag = current.Read( id );
		ApplyBag( pawn, bag );
		var view = new BagView( bag, desk, desk == default ? null : current.Read( desk ), nearby, message, false,
			unit, desk == default ? null : personnelConfig.Units[unit], desk != default && units.CanManage( actor, unit ),
			desk == default ? 0 : units.Capacity( unit ), desk != default && units.CanInspect( actor ),
			request.Action == "journal" ? JournalLines( units.Report( actor, request.Count, unit ) ) : null,
			request.Action == "journal" ? request.Count : 0, desk != default && units.CanCarry( actor, unit ) );
		if ( peer == Connection.Local ) InventoryChanged?.Invoke( view );
		else using ( Rpc.FilterInclude( peer ) ) ShowBag( Json.Serialize( view ) );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ShowBag( string raw ) => InventoryChanged?.Invoke( Json.Deserialize<BagView>( raw ) );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ShowNearby( string raw ) => UpdateNearby( Json.Deserialize<Item[]>( raw ) );

	void UpdateNearby( Item[] nearby ) => InventoryChanged?.Invoke( new( null, default, null, nearby, null, true ) );
}
