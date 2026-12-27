using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay.Units;

internal record Grade( string Id, string Name );
internal record PersonnelConfig( Grade[] Grades, string[] Officers, string[] RankManagers, Dictionary<string,string> Units )
{
	public static PersonnelConfig Default() => new(
		[
			new( "CDT", "Кадет" ), new( "PVT", "Рядовой" ), new( "CPL", "Капрал" ),
			new( "SGT", "Сержант" ), new( "SSG", "Старший сержант" ), new( "FSG", "Первый сержант" ),
			new( "2LT", "Младший лейтенант" ), new( "LT", "Лейтенант" ), new( "CPT", "Капитан" ),
			new( "MAJ", "Майор" ), new( "CMD", "Коммандер" ), new( "SCMD", "Старший коммандер" ),
			new( "MCMD", "Маршал-коммандер" )
		], ["2LT","LT","CPT","MAJ","CMD","SCMD","MCMD"], ["2LT","LT","CPT","MAJ","CMD","SCMD","MCMD"],
		new() { ["ct"] = "CT", ["501"] = "501-й легион", ["212"] = "212-й штурмовой батальон" } );
}

internal sealed class Personnel : IPersonnel
{
	readonly Grade[] grades;
	readonly HashSet<string> officers;
	public string BaseUnit => "ct";

	public Personnel( PersonnelConfig config )
	{
		grades = config.Grades.ToArray();
		officers = new( config.Officers );
		if ( grades.Length < 3 || grades[0].Id != "CDT" || grades[1].Id != "PVT" ||
			grades.Any( g => string.IsNullOrWhiteSpace( g.Name ) || string.IsNullOrWhiteSpace( g.Id ) ) ||
			grades.Select( g => g.Id ).Distinct().Count() != grades.Length ||
			officers.Any( r => !(Order( r ) > 1) ) || !config.RankManagers.All( officers.Contains ) ||
			!config.Units.ContainsKey( BaseUnit ) ) throw new UnitError( "InvalidPersonnelConfig" );
	}

	public Definition[] Definitions( PersonnelConfig config ) => config.Units.OrderByDescending( u => u.Key == BaseUnit )
		.Select( u => new Definition( u.Key, u.Value, 1_000_000, 2, grades.Skip( 1 ).Select( g => g.Id ).ToArray(), "personnel" ) ).ToArray();

	public int? Order( string rank )
	{
		for ( int i = 0; i < grades.Length; i++ )
			if ( grades[i].Id == rank ) return i;
		return null;
	}

	public bool Officer( string rank ) => officers.Contains( rank );
	public string Label( string rank ) => grades[Order( rank ) ?? throw new UnitError( "InvalidRank" )].Name;
	public string Rank( Participants data, Guid character ) => data.Grades.GetValueOrDefault( character, "CDT" );
	public string EntryRank( Participants data, Guid character, Definition unit ) => "PVT";
	public void SetRank( Participants data, Guid character, string rank )
	{
		if ( character == Guid.Empty || !(Order( rank ) > 0) ) throw new UnitError( "InvalidRank" );
		data.Grades[character] = rank;
	}
}

internal record ServiceRecord( string Rank, string Unit, Position Position );
internal record ServiceEvent( DateTime At, Operation Action, Guid By, string Reason, string Before, string After );

internal sealed partial class UnitService
{
	internal ServiceRecord Record( Guid id )
	{
		lock ( gate )
		{
			Require( !blocked && id != Guid.Empty, "DependencyUnavailable" );
			var m = state.Members.GetValueOrDefault( id );
			return new( personnel.Rank( state.Data, id ), m?.Unit, m?.Position ?? Position.None );
		}
	}

	internal ServiceEvent[] ServiceHistory( Guid id, int offset )
	{
		lock ( gate )
		{
			Require( !blocked && id != Guid.Empty && offset >= 0 );
			return state.History.AsEnumerable().Reverse().Where( e => e.Subject == id &&
				e.Command.Action is Operation.Enroll or Operation.Accept or Operation.Expel or Operation.Kick
				or Operation.Promote or Operation.Demote or Operation.SetRank or Operation.AssignCommander
				or Operation.RemoveCommander or Operation.Deputy or Operation.RemoveDeputy or Operation.Approve )
				.Where( e => e.Before != e.After && (e.Command.Action != Operation.Approve ||
					e.After.StartsWith( "Committed/" ) || e.After.StartsWith( "Approved/" )) )
				.Skip( offset ).Take( 10 ).Select( e => new ServiceEvent( e.Utc, e.Command.Action, e.Actor.Character,
					e.Command.Action == Operation.Approve ? state.Requests[e.Command.Target].Reason : e.Command.Reason,
					e.Before, e.After ) ).ToArray();
		}
	}
}
