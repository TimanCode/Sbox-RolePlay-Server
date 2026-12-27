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
		ledger = store?.Load() ?? new( 1, [] );
		if ( ledger.Schema != 1 ) throw new InvalidOperationException();
		foreach ( var change in ledger.Changes )
		{
			var e = change.Entry;
			var card = e.Card;
			if ( e.Account <= 0 || card.Id == Guid.Empty || card.Slot is < 1 or > 3 || !ValidNumber( card.Number ) ||
				!ValidName( card.Callsign ) || (entries.TryGetValue( card.Id, out var previous ) &&
				(previous.Archived || previous.Account != e.Account || previous.Card.Slot != card.Slot)) )
				throw new InvalidOperationException();
			entries[card.Id] = e;
		}
		var active = entries.Values.Where( e => !e.Archived ).ToArray();
		if ( active.DistinctBy( e => e.Card.Number ).Count() != active.Length ||
			active.DistinctBy( e => (e.Account, e.Card.Slot) ).Count() != active.Length ) throw new InvalidOperationException();
	}

	static bool ValidName( string name ) => name is { Length: >= 2 and <= 24 } && name.Any( char.IsLetter ) &&
		name.All( c => char.IsLetterOrDigit( c ) || c == '-' );
	static bool ValidNumber( string n ) => n?.Length == 7 && n.StartsWith( "CT-" ) && n.Skip( 3 ).All( c => c >= '0' && c <= '9' );

	public bool Contains( Guid id ) => entries.ContainsKey( id );
	public bool Known( long account ) => entries.Values.Any( e => e.Account == account );
	public CharacterCard[] Cards( long account ) => entries.Values.Where( e => e.Account == account && !e.Archived ).Select( e => e.Card ).ToArray();
	public CharacterEntry Find( string number ) => entries.Values.FirstOrDefault( e => !e.Archived && e.Card.Number == number );
	public CharacterEntry Active( Guid id ) => entries.TryGetValue( id, out var e ) && !e.Archived ? e : null;

	string Apply( CharacterEntry entry, string actor )
	{
		if ( failed ) throw new InvalidOperationException();
		var next = new CharacterLedger( 1, [.. ledger.Changes, new( entry, actor, DateTime.UtcNow )] );
		try { store?.Commit( next ); }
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
		for ( int i = 1; i <= 10000; i++ )
		{
			var number = $"CT-{i % 10000:D4}";
			if ( used.Contains( number ) ) continue;
			return Apply( new( account, new( legacy ?? Guid.NewGuid(), slot, number, name ), false ), legacy.HasValue ? "migration" : account.ToString() );
		}
		return "Нет свободных номеров";
	}

	public string Rename( long account, Guid id, string name )
	{
		if ( Active( id ) is not { } e || e.Account != account ) return "Персонаж недоступен";
		if ( !ValidName( name ) ) return "Допустимы буквы, цифры и дефис. Нужна хотя бы одна буква и 2–24 символа";
		return name == e.Card.Callsign ? null : Apply( e with { Card = e.Card with { Callsign = name } }, account.ToString() );
	}

	public string Renumber( Guid id, string number, string actor )
	{
		if ( Active( id ) is not { } e || string.IsNullOrWhiteSpace( actor ) || !ValidNumber( number ) ) return "Проверьте персонажа и формат CT-XXXX";
		if ( number == e.Card.Number ) return null;
		if ( Find( number ) != null ) return "Номер занят";
		return Apply( e with { Card = e.Card with { Number = number } }, actor );
	}

	public string Archive( Guid id, long actor ) => Active( id ) is { } e && actor > 0
		? Apply( e with { Archived = true }, actor.ToString() ) : "Персонаж недоступен";
}
