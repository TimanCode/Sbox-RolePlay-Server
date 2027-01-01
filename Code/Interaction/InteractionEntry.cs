namespace Roleplay;

public enum InteractionAction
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
	CabinOff,
	Root, Medicine, Communication, Gestures, ShowId, AskId, Inspect, CallHelp,
	Whisper, Speak, Shout, Nod, Shake, Take, Knock
}

public readonly record struct InteractionEntry( InteractionAction Action, string Label, string Status, string Tone, bool Active = false, bool Disabled = false );
