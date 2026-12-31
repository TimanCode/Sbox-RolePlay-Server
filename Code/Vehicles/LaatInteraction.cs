using System.Collections.Generic;

namespace Roleplay;

public enum AircraftAction
{
	Exit,
	BoardPilot,
	BoardCopilot,
	BoardTrooper,
	ToggleDoors,
	ToggleRamp,
	CycleCabin,
	CabinWhite,
	CabinRed,
	CabinGreen,
	CabinOff
}

public enum LaatMenuAction
{
	Exit,
	BoardPilot,
	BoardCopilot,
	BoardTrooper,
	ToggleDoors,
	ToggleRamp,
	CabinMenu,
	CabinWhite,
	CabinRed,
	CabinGreen,
	CabinOff
}

public readonly record struct LaatMenuEntry( LaatMenuAction Action, string Label, string Status, string Tone, bool Active = false );

public sealed partial class LaatSpace
{
	internal bool CanControlCabin( int station ) => station is Pilot or Copilot;

	// Matches the legacy F/H crew permissions: pilots always, troopers only while parked and closed.
	internal bool CanToggleDoors( int station ) => station <= Copilot || Parked && !Opening;
	internal bool CanToggleRamp( int station ) => station <= Copilot || Parked && !RampOpening;

	internal void SetCabin( CabinMode mode, int station )
	{
		if ( !CanControlCabin( station ) ) return;
		Cabin = mode;
	}

	internal int ReserveTarget( CharacterMovement pawn, int place )
	{
		if ( place < Pilot || place > Trooper || (!Parked && !(place == Trooper && LowHover)) || !AtEntrance( pawn, true ) || crew.Contains( pawn ) ) return 0;
		if ( place == Trooper )
			while ( place <= Capacity && !Free( place ) ) place++;
		if ( place > Capacity || !Free( place ) ) return 0;
		return place;
	}
}

public sealed partial class CharacterMovement
{
	internal bool HasAircraftMenuContext() => HasAircraftMenuContextFor( AimedAircraft( EyePosition, Aim.ToRotation().Forward ) );

	internal bool HasAircraftMenuContextFor( LaatSpace target )
	{
		if ( Life != Life.Alive || Unconscious ) return false;
		if ( Aircraft.IsValid() ) return StationId != 0;
		return Seat == Occupancy.OnFoot && !flying && !Carrying && !DatapadOpen && !Invisible && target.IsValid() && target.Near( this );
	}

	internal void BuildAircraftMenu( List<LaatMenuEntry> entries, bool lightsSubmenu ) =>
		BuildAircraftMenuFor( entries, lightsSubmenu, AimedAircraft( EyePosition, Aim.ToRotation().Forward ) );

	internal void BuildAircraftMenuFor( List<LaatMenuEntry> entries, bool lightsSubmenu, LaatSpace target )
	{
		entries.Clear();
		if ( Aircraft.IsValid() )
		{
			var ship = Aircraft;
			if ( lightsSubmenu )
			{
				if ( !ship.CanControlCabin( StationId ) ) return;
				entries.Add( new( LaatMenuAction.CabinWhite, "Белый", ship.Cabin == LaatSpace.CabinMode.White ? "включён" : "", "white", ship.Cabin == LaatSpace.CabinMode.White ) );
				entries.Add( new( LaatMenuAction.CabinRed, "Красный", ship.Cabin == LaatSpace.CabinMode.Red ? "включён" : "", "red", ship.Cabin == LaatSpace.CabinMode.Red ) );
				entries.Add( new( LaatMenuAction.CabinGreen, "Зелёный", ship.Cabin == LaatSpace.CabinMode.Green ? "включён" : "", "green", ship.Cabin == LaatSpace.CabinMode.Green ) );
				entries.Add( new( LaatMenuAction.CabinOff, "Выключить", ship.Cabin == LaatSpace.CabinMode.Off ? "выключен" : "", "off", ship.Cabin == LaatSpace.CabinMode.Off ) );
				return;
			}
			if ( ship.CanToggleDoors( StationId ) )
				entries.Add( new( LaatMenuAction.ToggleDoors, ship.Opening ? "Закрыть створки" : "Открыть створки", ship.Opening ? "открыты" : "закрыты", "doors", ship.Opening ) );
			if ( ship.CanToggleRamp( StationId ) )
				entries.Add( new( LaatMenuAction.ToggleRamp, ship.RampOpening ? "Поднять рампу" : "Опустить рампу", ship.RampOpening ? "открыта" : "закрыта", "ramp", ship.RampOpening ) );
			if ( ship.CanControlCabin( StationId ) )
				entries.Add( new( LaatMenuAction.CabinMenu, "Свет десанта", ship.CabinLabel, "lights" ) );
			if ( ship.ExitPoint( this, out _ ) )
				entries.Add( new( LaatMenuAction.Exit, "Выход", "покинуть борт", "exit" ) );
			return;
		}
		if ( Seat != Occupancy.OnFoot || flying || Carrying || DatapadOpen || Invisible ) return;
		var nearby = target;
		if ( !nearby.IsValid() || !nearby.Near( this ) ) return;
		if ( nearby.Parked )
		{
			entries.Add( new( LaatMenuAction.ToggleDoors, nearby.Opening ? "Закрыть створки" : "Открыть створки", nearby.Opening ? "открыты" : "закрыты", "doors", nearby.Opening ) );
			entries.Add( new( LaatMenuAction.ToggleRamp, nearby.RampOpening ? "Поднять рампу" : "Опустить рампу", nearby.RampOpening ? "открыта" : "закрыта", "ramp", nearby.RampOpening ) );
			if ( nearby.ReserveTarget( this, LaatSpace.Pilot ) != 0 )
				entries.Add( new( LaatMenuAction.BoardPilot, "Место пилота", "сесть за штурвал", "seat" ) );
			if ( nearby.ReserveTarget( this, LaatSpace.Copilot ) != 0 )
				entries.Add( new( LaatMenuAction.BoardCopilot, "Место второго пилота", "сесть за штурвал", "seat" ) );
		}
		if ( nearby.ReserveTarget( this, LaatSpace.Trooper ) != 0 )
			entries.Add( new( LaatMenuAction.BoardTrooper, nearby.Parked ? "Занять место десанта" : "Погрузка на зависании", nearby.Parked ? "десант" : "низкое зависание", "seat" ) );
	}

	internal static AircraftAction? ToAircraftAction( LaatMenuAction action ) => action switch
	{
		LaatMenuAction.Exit => AircraftAction.Exit,
		LaatMenuAction.BoardPilot => AircraftAction.BoardPilot,
		LaatMenuAction.BoardCopilot => AircraftAction.BoardCopilot,
		LaatMenuAction.BoardTrooper => AircraftAction.BoardTrooper,
		LaatMenuAction.ToggleDoors => AircraftAction.ToggleDoors,
		LaatMenuAction.ToggleRamp => AircraftAction.ToggleRamp,
		LaatMenuAction.CabinWhite => AircraftAction.CabinWhite,
		LaatMenuAction.CabinRed => AircraftAction.CabinRed,
		LaatMenuAction.CabinGreen => AircraftAction.CabinGreen,
		LaatMenuAction.CabinOff => AircraftAction.CabinOff,
		_ => null
	};
}
