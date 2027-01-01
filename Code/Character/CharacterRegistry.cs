using System;
using System.Collections.Generic;
using System.Linq;
using Roleplay.Persistence;

namespace Roleplay;

internal record CharacterCard( Guid Id, int Slot, string Number, string Callsign );
internal record CharacterEntry( long Account, CharacterCard Card, bool Archived );
internal record CharacterChange( CharacterEntry Entry, string Actor, DateTime At );
internal record CharacterLedger( int Schema, CharacterChange[] Changes );

internal sealed class CharacterRegistry
{
	readonly ICommitStore<CharacterLedger> store;
	readonly Dictionary<Guid, CharacterEntry> entries = new();
	CharacterLedger ledger;
	bool failed;

	public CharacterRegistry( ICommitStore<CharacterLedger> store )
	{
		this.store = store;
		ledger = store?.Load() ?? new( 2, [] );
		if ( ledger.Schema is not (1 or 2) ) throw new InvalidOperationException();
		var manual = new HashSet<Guid>();
		foreach ( var change in ledger.Changes )
		{
			var e = change.Entry;
			var card = e.Card;
			if ( e.Account <= 0 || card.Id == Guid.Empty || card.Slot is < 1 or > 3 || !(Legacy( card.Number ) || ledger.Schema == 2 && ValidNumber( card.Number )) ||
				!ValidName( card.Callsign ) || (entries.TryGetValue( card.Id, out var previous ) &&
				(previous.Archived || previous.Account != e.Account || previous.Card.Slot != card.Slot)) )
				throw new InvalidOperationException();
			if ( entries.TryGetValue( card.Id, out var prior ) && prior.Card.Number != card.Number )
				manual.Add( card.Id );
			entries[card.Id] = e;
		}
		var active = entries.Values.Where( e => !e.Archived ).ToArray();
		if ( active.DistinctBy( e => e.Card.Number ).Count() != active.Length ||
			active.DistinctBy( e => (e.Account, e.Card.Slot) ).Count() != active.Length ) throw new InvalidOperationException();
		if ( ledger.Schema == 1 ) Migrate( active, manual );
		else if ( active.Any( e => !ValidNumber( e.Card.Number ) ) ) throw new InvalidOperationException();
	}

	void Migrate( CharacterEntry[] active, HashSet<Guid> manual )
	{
		var used = new HashSet<string>();
		var changes = ledger.Changes.ToList();
		foreach ( var e in active.OrderByDescending( e => manual.Contains( e.Card.Id ) ) )
		{
			var number = manual.Contains( e.Card.Id ) ? "CT-01-" + e.Card.Number.Substring( 3 ) : Allocate( used );
			if ( number == null || !used.Add( number ) ) throw new InvalidOperationException();
			var updated = e with { Card = e.Card with { Number = number } };
			entries[e.Card.Id] = updated;
			changes.Add( new( updated, "batch-migration", DateTime.UtcNow ) );
		}
		ledger = new( 2, changes.ToArray() );
		store.Commit( ledger );
	}

	static bool ValidName( string name ) => name is { Length: >= 2 and <= 24 } && name.Any( char.IsLetter ) &&
		name.All( c => char.IsLetterOrDigit( c ) || c == '-' );
	static bool Digits( string s ) => s.All( c => c >= '0' && c <= '9' );
	static bool Legacy( string n ) => n?.Length == 7 && n.StartsWith( "CT-", StringComparison.Ordinal ) && Digits( n.Substring( 3 ) );
	internal static bool ValidNumber( string n ) => n?.Length == 10 && n.StartsWith( "CT-", StringComparison.Ordinal ) &&
		n[5] == '-' && Digits( n.Substring( 3, 2 ) ) && Digits( n.Substring( 6 ) );

	// Exclude known designations in every production batch. Admin assignments bypass this list.
	static readonly HashSet<int> Reserved = new()
	{
		0, 99, 408, 411, 782, 1004, 1010, 1049, 1138, 1140, 1207, 1262, 1409, 2010, 2224,
		3636, 5052, 5385, 5555, 5576, 5597, 6116, 6922, 7567, 8826, 9934
	};

	internal static string Allocate( HashSet<string> used )
	{
		for ( int batch = 1; batch <= 99; batch++ )
		{
			var start = Random.Shared.Next( 10000 );
			// A step coprime to 10000 visits each suffix once, even in a nearly full batch.
			var step = 10 * Random.Shared.Next( 1000 ) + 3;
			for ( int i = 0; i < 10000; i++ )
			{
				int suffix = (start + i * step) % 10000;
				if ( Reserved.Contains( suffix ) ) continue;
				var number = $"CT-{batch:D2}-{suffix:D4}";
				if ( !used.Contains( number ) ) return number;
			}
		}
		return null;
	}

	public bool Contains( Guid id ) => entries.ContainsKey( id );
	public bool Known( long account ) => entries.Values.Any( e => e.Account == account );
	public CharacterCard[] Cards( long account ) => entries.Values.Where( e => e.Account == account && !e.Archived ).Select( e => e.Card ).ToArray();
	public CharacterEntry Find( string number ) => entries.Values.FirstOrDefault( e => !e.Archived && e.Card.Number == number );
	public CharacterEntry Active( Guid id ) => entries.TryGetValue( id, out var e ) && !e.Archived ? e : null;

	string Apply( CharacterEntry entry, string actor, Action<ICommitStore<CharacterLedger>, CharacterLedger> persist = null )
	{
		if ( failed ) throw new InvalidOperationException();
		var next = new CharacterLedger( 2, [.. ledger.Changes, new( entry, actor, DateTime.UtcNow )] );
		try
		{
			if ( persist != null ) persist( store, next );
			else store?.Commit( next );
		}
		catch { failed = true; throw; }
		ledger = next;
		entries[entry.Card.Id] = entry;
		return null;
	}

	public string Create( long account, int slot, string name, Guid? legacy = null )
	{
		if ( account <= 0 || slot is < 1 or > 3 || Cards( account ).Any( c => c.Slot == slot ) ||
			legacy.HasValue && (Known( account ) || legacy == Guid.Empty || entries.ContainsKey( legacy.Value )) )
			return "Слот недоступен";
		if ( !ValidName( name ) ) return "Позывной должен содержать 2–24 символа и хотя бы одну букву";
		var used = entries.Values.Where( e => !e.Archived ).Select( e => e.Card.Number ).ToHashSet();
		var number = Allocate( used );
		if ( number == null ) return "Нет свободных номеров";
		return Apply( new( account, new( legacy ?? Guid.NewGuid(), slot, number, name ), false ), legacy.HasValue ? "migration" : account.ToString() );
	}

	public string Rename( long account, Guid id, string name )
	{
		if ( Active( id ) is not { } e || e.Account != account ) return "Персонаж недоступен";
		if ( !ValidName( name ) ) return "Допустимы буквы, цифры и дефис. Нужна хотя бы одна буква и 2–24 символа";
		return name == e.Card.Callsign ? null : Apply( e with { Card = e.Card with { Callsign = name } }, account.ToString() );
	}

	public string Renumber( Guid id, string number, string actor )
	{
		if ( Active( id ) is not { } e || string.IsNullOrWhiteSpace( actor ) || !ValidNumber( number ) ) return "Проверьте персонажа и формат CT-XX-XXXX";
		if ( number == e.Card.Number ) return null;
		if ( Find( number ) != null ) return "Номер занят";
		return Apply( e with { Card = e.Card with { Number = number } }, actor );
	}

	public string Archive( Guid id, long actor, Action<ICommitStore<CharacterLedger>, CharacterLedger> persist = null ) => Active( id ) is { } e && actor > 0
		? Apply( e with { Archived = true }, actor.ToString(), persist ) : "Персонаж недоступен";
}
