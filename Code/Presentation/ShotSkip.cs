namespace Schiffe.Presentation;

/// <summary>
/// Skips the shot sequence on screen (GDD §6.2: a sinking is "skippable"): Space, or a click while something is playing, completes
/// the running presentation at once. Markers, fires and the sunk reveal all end in their final state (<see cref="IPresentationStep.Complete"/>).
/// Input is locked while a volley plays, so the click can't fire a shot by accident.
/// </summary>
public sealed class ShotSkip : Component
{
	private PresentationQueue _queue;

	/// <summary>
	/// What a press does (also for automation). A launch camera goes first: the order plays on in the overview, and the next press skips
	/// that too.
	/// </summary>
	public void Skip()
	{
		_queue ??= Scene.GetAllComponents<PresentationQueue>().FirstOrDefault();
		if ( _queue is { IsIdle: false } && TacticalCamera.Current?.CancelFollow() != true )
		{
			_queue.Skip();
		}
	}

	protected override void OnUpdate()
	{
		if ( Input.Keyboard.Pressed( "space" ) || Input.Pressed( "Attack1" ) )
		{
			Skip();
		}
	}
}
