using System;
using Sandbox.UI;

namespace Roleplay;

public sealed class ChatEntry : TextEntry
{
	public ChatEntry() => ElementName = "textentry";

	internal Action<int> Recall { get; set; }

	public override void OnButtonTyped( ButtonEvent e )
	{
		if ( e.Button is "up" or "down" && Recall != null )
		{
			e.StopPropagation = true;
			Recall( e.Button == "up" ? -1 : 1 );
			return;
		}
		base.OnButtonTyped( e );
	}
}
