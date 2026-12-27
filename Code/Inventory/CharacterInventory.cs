using System;
using Roleplay.Units;

namespace Roleplay;

internal record BagRequest( string Action, Guid Id = default, Place To = null, int Count = 0,
	long Revision = 0, Guid Warehouse = default, long StockRevision = 0 );
internal record BagView( Bag Bag, Guid Warehouse, Bag Stock, Item[] Nearby, string Message, bool Automatic = false );

public sealed partial class CharacterLab
{
	[Property] public bool SampleStock { get; set; } = true;
	[Property] public float WarehouseRange { get; set; } = 410;
	InventoryStore stock;
	readonly Dictionary<Guid, GameObject> parcels = new();
	internal event Action<BagView> InventoryChanged;

	bool AtWarehouse( Actor actor ) => sessions.Values.Any( s => s.Character == actor.Character && Current( s )
		&& s.Pawn.IsValid() && s.Pawn.Life == Life.Alive && !s.Pawn.Unconscious
		&& s.Pawn.WorldPosition.Distance( WorldPosition ) <= WarehouseRange );

	static void ApplyBag( CharacterMovement pawn, Bag bag )
	{
		pawn.Overloaded = bag.Mass() > Items.Capacity;
		pawn.InventoryOutfit = bag.WornGarments();
	}

	void BindInventory( Session session )
	{
		if ( stock == null || units == null || session.Guest ) return;
		var pawn = session.Pawn;
		var id = session.Character;
		if ( SampleStock && !Application.IsDedicatedServer && !stock.Current.Bags.ContainsKey( id ) )
		{
			units.ChangeBag( id, 0, (_, bag) =>
			{
				foreach ( var item in Items.SampleArmor() ) bag.Receive( item );
				bag.Receive( new( Guid.NewGuid(), "pack", 1, new( Pocket.Grid ), new() ) );
			} );
		}
		ApplyBag( pawn, stock.Current.Read( id ) );
		pawn.Died = () =>
		{
			var bag = stock.Current.Read( id );
			if ( !bag.List.Any( i => i.At.Area == Pocket.Quick ) ) return;
			try
			{
				units.ChangeBag( id, bag.Revision, (data, current) =>
				{
					foreach ( var i in current.List.Where( i => i.At.Area == Pocket.Quick ).ToArray() )
						data.DropItem( current, i, FloorSpot( pawn, i.At.X ) );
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
			renderer.Model = Model.Cube;
			renderer.Tint = new Color( 0.85f, 0.52f, 0.17f );
			go.Enabled = true;
			if ( Networking.IsActive ) go.NetworkSpawn();
			parcels[id] = go;
		}
	}

	internal void InventoryAction( BagRequest request )
	{
		if ( Authority ) HandleBag( Connection.Local, request );
		else AskBag( Json.Serialize( request ) );
	}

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
		if ( automatic || request.Action == "read" )
		{
			if ( RealTime.NowDouble < session.NextNearby ) return;
			session.NextNearby = RealTime.NowDouble + 0.25;
		}
		else
		{
			if ( RealTime.NowDouble < session.NextInventory ) return;
			session.NextInventory = RealTime.NowDouble + 0.06;
		}
		bool Near( Spot point )
		{
			var end = new Vector3( point.X, point.Y, point.Z + 5 );
			return pawn.WorldPosition.Distance( end ) < 100 && !Scene.Trace.Ray( pawn.WorldPosition + Vector3.Up * 36, end )
				.IgnoreGameObjectHierarchy( pawn.GameObject ).Run().Hit;
		}
		var id = actor.Character;
		var desk = automatic ? Guid.Empty : units.Warehouse( actor );
		string message = null;
		try
		{
			switch ( request.Action )
			{
				case "nearby":
				case "read": break;
				case "deposit":
				case "withdraw":
					if ( desk == default || request.Warehouse != desk ) throw new UnitError( "InvalidTerminal" );
					bool deposit = request.Action == "deposit";
					var result = units.Execute( actor, new( Guid.NewGuid(), deposit ? Units.Operation.Deposit : Units.Operation.Withdraw,
						request.Id, Terminal: desk, SourceRevision: deposit ? request.Revision : request.StockRevision,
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
				"NoSpace" => "Предмет не помещается",
				"Stale" or "ItemNotFound" => "Содержимое изменилось. Повторите действие",
				"OverCapacity" => "Склад заполнен",
				"OutOfRange" or "InvalidTerminal" => "Слишком далеко",
				_ => "Операция недоступна · " + e.Message
			};
		}
		var current = stock.Current;
		var nearby = current.Ground.Values.Where( d => Near( d.Position ) ).Take( Items.Columns * Items.GroundRows )
			.Select( d => d.Item ).ToArray();
		if ( automatic && session.NearbyIds.SequenceEqual( nearby.Select( i => i.Id ) ) ) return;
		session.NearbyIds = nearby.Select( i => i.Id ).ToArray();
		var bag = current.Read( id );
		ApplyBag( pawn, bag );
		var view = new BagView( bag, desk, desk == default ? null : current.Read( desk ), nearby, message, automatic );
		if ( peer == Connection.Local ) InventoryChanged?.Invoke( view );
		else using ( Rpc.FilterInclude( peer ) ) ShowBag( Json.Serialize( view ) );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ShowBag( string raw ) => InventoryChanged?.Invoke( Json.Deserialize<BagView>( raw ) );
}
