using System;
using static Roleplay.InteractionAction;

namespace Roleplay;

public sealed class GroundParcel : Component
{
	[Sync( SyncFlags.FromHost )] public Guid ItemId { get; set; }
}

public sealed partial class CharacterCamera
{
	Component FindInteraction()
	{
		if ( pawn.Aircraft.IsValid() ) return pawn.Aircraft;
		var camera = Scene.Camera;
		if ( !camera.IsValid() ) return null;
		var start = camera.WorldPosition;
		var forward = camera.WorldRotation.Forward;
		float range = start.Distance( pawn.WorldPosition ) + 125;
		var end = pawn.InteractionRay( start, forward, range, out var other );
		if ( other.IsValid() && other != pawn && pawn.InReach( other ) ) return other;

		GroundParcel closest = null;
		float limit = start.Distance( end ) + 4;
		foreach ( var item in Scene.GetAllComponents<GroundParcel>() )
		{
			if ( item.WorldPosition.Distance( pawn.WorldPosition ) >= 100 ) continue;
			var along = Vector3.Dot( item.WorldPosition - start, forward );
			if ( along < 0 || along >= limit || (start + forward * along).Distance( item.WorldPosition ) > 12 ) continue;
			closest = item;
			limit = along;
		}
		if ( closest.IsValid() ) return closest;
		var hit = Scene.Trace.Ray( start, start + forward * range ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( hit.GameObject.IsValid() && hit.EndPosition.Distance( pawn.WorldPosition ) < 120
			&& hit.GameObject.GetComponentInParent<TestDoor>() is { } door ) return door;
		var ship = TargetedAircraft();
		if ( pawn.HasAircraftMenuContextFor( ship ) ) return ship;
		return pawn;
	}

	bool BuildInteraction()
	{
		menuEntries.Clear();
		interactionMenu.Heading = page switch
		{
			CabinMenu => "Свет десанта",
			Medicine => "Медицина",
			Communication => "Связь",
			Gestures => "Анимации",
			_ => "Взаимодействие"
		};
		interactionMenu.Subtitle = "";
		if ( focus is LaatSpace ship )
		{
			if ( !pawn.HasAircraftMenuContextFor( ship ) || pawn.Aircraft.IsValid() && pawn.Aircraft != ship ) return false;
			pawn.BuildAircraftMenuFor( menuEntries, page == CabinMenu, ship );
			interactionMenu.Title = "LAAT / i";
			interactionMenu.Subtitle = pawn.Aircraft.IsValid()
				? pawn.StationId == LaatSpace.Pilot ? "Пилот" : pawn.StationId == LaatSpace.Copilot ? "Второй пилот" : $"Десант {Math.Max( 0, pawn.StationId - 2 ):00}"
				: ship.Parked ? "На земле" : "Низкое зависание";
			return menuEntries.Count > 0;
		}
		if ( pawn.Aircraft.IsValid() || pawn.Invisible ) return false;
		void Add( InteractionAction action, string label, string status = "", bool disabled = false, bool active = false )
			=> menuEntries.Add( new( action, label, status, "", active, disabled ) );

		if ( focus is GroundParcel item )
		{
			if ( item.WorldPosition.Distance( pawn.WorldPosition ) >= 100 ) return false;
			interactionMenu.Title = "Предмет";
			Add( Take, "Подобрать", item.GameObject.Name );
		}
		else if ( focus is TestDoor door )
		{
			if ( door.WorldPosition.Distance( pawn.WorldPosition ) > 200 ) return false;
			interactionMenu.Title = "Дверь";
			Add( Knock, "Постучать", "RP-чат" );
		}
		else if ( focus is CharacterMovement other )
		{
			bool self = other == pawn;
			if ( !self && !pawn.InReach( other ) ) return false;
			interactionMenu.Title = self ? "Персонаж" : "Другой персонаж";
			if ( page == Medicine )
			{
				Add( Inspect, self ? "Осмотреть себя" : "Осмотреть", self ? "Состояние" : "Внешние признаки" );
				Add( CallHelp, "Позвать медика", "Крик · 40 м" );
			}
			else if ( page == Communication )
			{
				var mode = CharacterLab.LocalLab()?.SpeechMode;
				interactionMenu.Subtitle = "Режим RP-чата";
				Add( Whisper, "Шёпот", "3 м", active: mode == Whisper );
				Add( Speak, "Обычная речь", "15 м", active: mode == Speak );
				Add( Shout, "Крик", "40 м", active: mode == Shout );
			}
			else if ( page == Gestures )
			{
				Add( Nod, "Кивнуть", "Да" );
				Add( Shake, "Покачать головой", "Нет" );
			}
			else
			{
				Add( Medicine, "Медицина" );
				if ( self ) Add( Communication, "Связь", "RP-чат" );
				bool noCard = string.IsNullOrWhiteSpace( pawn.CharacterNumber );
				bool unconscious = !self && other.Unconscious;
				Add( ShowId, "Показать ID-карту", noCard ? "Нет карты" : unconscious ? "Без сознания" : self ? "Рядом · 3 м" : "Лично", noCard || unconscious );
				if ( self ) Add( Gestures, "Анимации" );
				else Add( AskId, "Запросить ID", unconscious ? "Без сознания" : "По согласию", unconscious );
			}
		}
		return menuEntries.Count > 0;
	}

	void ChooseInteraction( InteractionEntry entry )
	{
		if ( entry.Disabled ) return;
		var action = entry.Action;
		if ( action is CabinMenu or Medicine or Communication or Gestures )
		{
			page = action;
			RefreshInteraction();
			return;
		}
		if ( focus is LaatSpace ship && CharacterMovement.ToAircraftAction( action ) is { } request )
			pawn.UseAircraftAction( request, ship );
		else if ( CharacterLab.LocalLab() is { } lab )
		{
			if ( focus is GroundParcel item ) lab.InventoryAction( new( "take", item.ItemId ) );
			else if ( action is Whisper or Speak or Shout ) lab.SpeechMode = action;
			else if ( action == Knock ) lab.SubmitChat( "/me стучит в дверь." );
			else if ( action == CallHelp ) lab.SubmitChat( "/y Нужен медик!" );
			else if ( focus is CharacterMovement actor ) lab.Interact( action, actor.GameObject.Id );
		}
		CloseInteraction();
	}
}
