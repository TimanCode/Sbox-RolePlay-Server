using System;
using Roleplay.Units;

namespace Roleplay;

internal record Blueprint( string Type, int[] Costs, int Seconds );
internal record ProductionView( Guid Point, long Revision, Blueprint[] Recipes, Item[] Personal, Item Hand,
	Item[] Local, Item[] Truck, Order[] Queue, DateTime Now, bool Allowed, string Notice );

public sealed partial class CharacterLab
{
	internal event Action<ProductionView> ProductionChanged;

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ShowProduction( string raw ) => ProductionChanged?.Invoke( Json.Deserialize<ProductionView>( raw ) );

	void Produce( Connection peer, Actor actor, CharacterMovement pawn, BagRequest request )
	{
		var point = Scene.GetAllComponents<ProductionPoint>().FirstOrDefault( p => p.GameObject.Id == request.Warehouse );
		var unit = units.ProductionUnit( actor );
		if ( unit == null || !point.IsValid() || !point.Near( pawn ) || pawn.DatapadOpen || pawn.Seat != Occupancy.OnFoot ) return;
		bool loader = point.Kind == StationKind.Loader;
		bool supply = point.Kind == StationKind.Supply;
		var truck = loader ? null : point.Docked();
		var now = DateTime.UtcNow;
		var character = actor.Character;
		bool allowed = units.ProductionUnit( actor, true ) == unit;
		var recipes = loader || supply ? Array.Empty<Blueprint>() : ProductionRecipe.Catalog()
			.Where( r => r.Station == point.Kind && (string.IsNullOrEmpty( r.Unit ) || r.Unit == unit) &&
				r.Product != null && Items.Types.ContainsKey( r.Product ) && r.Seconds is > 0 and <= 86400 )
			.Select( r => new Blueprint( r.Product, [r.Technical, r.Weapons, r.Medical], r.Seconds ) ).ToArray();
		string Key( ProductionPoint p ) => $"{p.GameObject.Id}/{unit}";
		Freight Read( ProductionPoint p ) => stock.Current.Freight.GetValueOrDefault( Key( p ) ) ?? new();
		var action = request.Action;
		string message = null;
		try
		{
			if ( !point.Available && action != "factory.read" ) throw new UnitError( "Busy" );
			if ( action == "factory.drive" && loader ) pawn.Board( point );
			else if ( action != "factory.read" || Read( point ).Queue.FirstOrDefault()?.Until <= now )
			{
				units.ChangeBag( character, action == "factory.read" ? stock.Current.Read( character ).Revision : request.Revision, (data, bag) =>
				{
					Freight Edit( ProductionPoint p )
					{
						if ( !data.Freight.TryGetValue( Key( p ), out var store ) ) data.Freight[Key( p )] = store = new();
						return store;
					}
					var local = Edit( point );
					var vehicle = truck.IsValid() ? Edit( truck ) : null;
					local.Finish( now );
					int n = request.Count;
					string key = request.Unit;
					bool material = Freight.Materials.Contains( key );
					var item = local.Goods.FirstOrDefault( i => i.Id == request.Id );
					if ( n < 1 ) throw new UnitError( "InvalidQuantity" );
					void Receive( string type )
					{
						if ( n > Items.Types[type].Limit ) throw new UnitError( "InvalidQuantity" );
						bag.Receive( new( Guid.NewGuid(), type, n, new( Pocket.Grid ) ) );
					}
					switch ( action )
					{
						case "factory.read": break;
						case "factory.give" when supply && material: Receive( key ); break;
						case "factory.fill" when supply && material && vehicle != null && n <= 5000:
							vehicle.Add( key, n ); break;
						case "factory.load" when loader:
							var own = bag.Find( request.Id );
							if ( !Freight.Materials.Contains( own.Type ) || n > own.Count ) throw new UnitError( "InvalidQuantity" );
							Freight.Remove( own.At.Area == Pocket.Pack ? bag.Pack().Contents : bag.List, own, n );
							local.Add( own.Type, n );
							break;
						case "factory.store" when loader && bag.Hand != null:
							if ( n > bag.Hand.Count ) throw new UnitError( "InvalidQuantity" );
							Freight.Merge( local.Goods, bag.Hand.Type, n );
							bag.Hand = Freight.Rest( bag.Hand, n );
							break;
						case "factory.take" when item != null:
						case "factory.ship" when item != null && vehicle != null:
							Freight.Remove( local.Goods, item, n );
							if ( action == "factory.ship" )
							{
								if ( item.Packed ) Freight.Merge( vehicle.Goods, item.Type, n );
								else vehicle.Add( item.Type, n );
							}
							else if ( item.Packed ) Freight.Carry( bag, item with { Count = n } );
							else Receive( item.Type );
							break;
						case "factory.start" when allowed:
							var r = recipes.FirstOrDefault( x => x.Type == key ) ?? throw new UnitError( "InvalidTarget" );
							local.Start( key, r.Costs, n, r.Seconds, bag, vehicle, now );
							break;
						case "factory.cancel" when allowed: local.Cancel( request.Id, now ); break;
						default: throw new UnitError( "PermissionDenied" );
					}
				} );
			}
		}
		catch ( UnitError e )
		{
			message = e.Message switch
			{
				"Busy" => "Погрузчик занят или посадка недоступна",
				"HandsFull" => "Сначала разгрузите ящик",
				"InsufficientMaterials" => "Недостаточно компонентов",
				"InvalidQuantity" => "Проверьте количество и свободные места в очереди",
				"NoSpace" => "Нет места в инвентаре",
				"Stale" => "Содержимое изменилось",
				_ => "Операция недоступна"
			};
		}
		var current = stock.Current.Read( character );
		ApplyBag( pawn, current );
		var localStore = Read( point );
		var view = new ProductionView( point.GameObject.Id, current.Revision, recipes,
			current.Visible().Where( i => Freight.Materials.Contains( i.Type ) ).ToArray(), current.Hand,
			localStore.Goods.ToArray(), truck.IsValid() ? Read( truck ).Goods.ToArray() : null,
			localStore.Queue.ToArray(), now, allowed, message );
		if ( peer == Connection.Local ) ProductionChanged?.Invoke( view );
		else using ( Rpc.FilterInclude( peer ) ) ShowProduction( Json.Serialize( view ) );
	}
}
