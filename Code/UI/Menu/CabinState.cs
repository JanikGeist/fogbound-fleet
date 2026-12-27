using System;
using System.Collections.Generic;
using System.Linq;
using Schiffe.Core.Flags;
using Schiffe.Core.Progress;
using Schiffe.Core.Util;
using Schiffe.Game;
using Schiffe.Presentation;

namespace Schiffe.UI;

/// <summary>The tabs of the Cabin.</summary>
public enum CabinTab
{
	/// <summary>The flag maker.</summary>
	Flag,

	/// <summary>The titles.</summary>
	Title,

	/// <summary>The victory effects.</summary>
	Effect,
}

/// <summary>Where the flag being made stands.</summary>
public enum FlagStatus
{
	/// <summary>It is the player's flag.</summary>
	Saved,

	/// <summary>It can be saved.</summary>
	Unsaved,

	/// <summary>Too close to a real flag.</summary>
	TooClose,

	/// <summary>The player does not have its emblem.</summary>
	EmblemLocked,
}

/// <summary>The rows of the flag maker, in the order the arrow keys go through them.</summary>
public enum FlagRow
{
	/// <summary>The pattern.</summary>
	Pattern,

	/// <summary>Which of the flag's colours is being picked.</summary>
	Slot,

	/// <summary>The colour in that place.</summary>
	Colour,

	/// <summary>The emblem.</summary>
	Emblem,

	/// <summary>Where the emblem sits.</summary>
	Place,

	/// <summary>How large it is.</summary>
	Size,

	/// <summary>The cut of the cloth.</summary>
	Cut,
}

/// <summary>
/// The Cabin: the flag being made, which title and effect are looked at, and what can be done with them. What was bought is up to
/// <see cref="AnchorLedger"/>, what is worn up to <see cref="Loadout"/>. A flag that is not saved stays here while the menu is open.
/// </summary>
public sealed class CabinState
{
	/// <summary>The ship on show: the largest flag, and a deck for the effects.</summary>
	public const string ShipId = "battleship";

	/// <summary>Number of <see cref="Slot"/> that stands for the emblem's colour.</summary>
	public const int EmblemSlot = 3;

	/// <summary>Categories of the flag maker, for <see cref="IsFolded"/>.</summary>
	public const string PatternFold = "pattern", ColourFold = "colours", EmblemFold = "emblem", CutFold = "cut";

	private const int SizeStep = 5;

	private static readonly HashSet<string> Folded = new(); // kept until the game closes, like the shop's
	private static int _foldVersion;

	private FlagDesign _saved = Loadout.Flag;
	private FlagDesign _flying; // what the ship was last given, null for the player's own flag
	private CabinTab? _viewed; // the tab the camera was last placed for

	/// <summary>The open tab.</summary>
	public CabinTab Tab { get; private set; }

	/// <summary>The flag on the drawing board.</summary>
	public FlagDesign Draft { get; private set; } = Loadout.Flag;

	/// <summary>Which colour the swatches change: 0 to 2, or <see cref="EmblemSlot"/>.</summary>
	public int Slot { get; private set; }

	/// <summary>Id of the title looked at, or empty for none.</summary>
	public string Title { get; private set; } = Loadout.Title;

	/// <summary>Id of the victory effect looked at, or empty for none.</summary>
	public string Effect { get; private set; } = Loadout.Effect;

	/// <summary>A purchase: the question before it and what stands in the way.</summary>
	public PurchaseState Purchase { get; } = new();

	/// <summary>True while the player is asked what to do with a flag that isn't saved.</summary>
	public bool Leaving { get; private set; }

	/// <summary>The row the arrow keys change.</summary>
	public FlagRow Row { get; private set; }

	/// <summary>True once the arrow keys were used in the flag maker, until the next click: the row shows.</summary>
	public bool Keyboard { get; private set; }

	/// <summary>Goes up when the arrow keys moved something that may be out of view.</summary>
	public int Moves { get; private set; }

	/// <summary>True when the flag has changes that are not saved.</summary>
	public bool Dirty => Draft != _saved;

	/// <summary>Where the flag stands.</summary>
	public FlagStatus Status => !Dirty ? FlagStatus.Saved
		: RealFlags.IsTooClose( Draft ) ? FlagStatus.TooClose
		: Draft.EmblemReward is { } emblem && !Loadout.Owns( emblem ) ? FlagStatus.EmblemLocked
		: FlagStatus.Unsaved;

	/// <summary>The places of the flag that have a colour, as <see cref="Slot"/> numbers.</summary>
	public IReadOnlyList<int> Slots => Enumerable.Range( 0, Draft.ColourCount ).Concat( Draft.IsNone || Draft.Emblem == FlagDesign.NoEmblem ? Array.Empty<int>() : new[] { EmblemSlot } ).ToList();

	/// <summary>What the title or effect tab has selected; null for none.</summary>
	public Reward Selected => Rewards.Find( SelectedId );

	/// <summary>What the title or effect tab has selected, as an id; empty for none.</summary>
	public string SelectedId => Tab == CabinTab.Title ? Title : Effect;

	/// <summary>The title or effect the player wears, depending on the tab.</summary>
	public string WornId => Tab == CabinTab.Title ? Loadout.Title : Loadout.Effect;

	/// <summary>The emblems of the grid as short ids, "none" first.</summary>
	public static IReadOnlyList<string> Emblems { get; } = Rewards.Of( RewardKind.Emblem ).Select( r => r.ShortId ).Prepend( FlagDesign.NoEmblem ).ToList();

	/// <summary>True when only the heading of a category shows.</summary>
	public static bool IsFolded( string category ) => Folded.Contains( category );

	/// <summary>Folds or opens a category.</summary>
	public static void ToggleFold( string category )
	{
		_foldVersion++;
		if ( !Folded.Remove( category ) )
		{
			Folded.Add( category );
		}
	}

	/// <summary>
	/// The titles or effects of the open tab by category: what the player has, what is sold, what comes with an achievement. Empty ones are
	/// left out. <c>Id</c> is for <see cref="IsFolded"/>, <c>Name</c> a localization token.
	/// </summary>
	public IEnumerable<(string Id, string Name, IReadOnlyList<Reward> Rewards)> Groups => Rewards.Of( Tab == CabinTab.Title ? RewardKind.Title : RewardKind.Effect )
		.GroupBy( r => Loadout.Owns( r ) ? 0 : r.Item is not null ? 1 : 2 ).OrderBy( g => g.Key )
		.Select( g => ($"{Tab}.{g.Key}", g.Key switch { 0 => "cabin.owned", 1 => "cabin.group.sold", _ => "cabin.group.earned" }, (IReadOnlyList<Reward>)g.ToList()) );

	/// <summary>Everything the Cabin shows, for UI hashes.</summary>
	public int Hash => HashCode.Combine( _foldVersion, HashCode.Combine( Tab, Draft, _saved, Slot, Title, Effect, Leaving ), HashCode.Combine( Row, Keyboard ), Purchase.Hash, Loadout.Version, UiPalette.Css, SettingsStore.LargeUiCss );

	/// <summary>The screen opens.</summary>
	public void Open()
	{
		(Title, Effect) = (Loadout.Title, Loadout.Effect);
		(Leaving, Keyboard, _viewed) = (false, false, null);
		Moves++;
	}

	/// <summary>The screen is gone, whatever took it away.</summary>
	public void Close( ShipyardPreview stage )
	{
		(Leaving, _flying) = (false, null);
		stage.Flag = null;
		Purchase.Cancel();
		VictoryEffects.StopPreview();
	}

	/// <summary>Every frame while the screen is open: keys, and the ship on show. True when the player leaves.</summary>
	public bool Update( ShipyardPreview stage )
	{
		if ( !Dirty )
		{
			Draft = _saved = Loadout.Flag; // the emblem can come or go when s&box answers
		}

		if ( stage.IsValid() )
		{
			UpdateStage( stage );
		}

		return ReadKeys( stage );
	}

	private void UpdateStage( ShipyardPreview stage )
	{
		if ( _viewed != Tab )
		{
			_viewed = Tab;
			Look( stage, Tab == CabinTab.Flag );
		}

		// A flag that is too close to a real one is not hoisted either.
		var wanted = Tab != CabinTab.Flag || !Dirty ? null : RealFlags.IsTooClose( Draft ) ? _flying : Draft;
		if ( wanted != _flying && FlagArt.TryPrepareCloth( wanted ?? Loadout.Flag ) )
		{
			stage.Flag = _flying = wanted;
		}
	}

	/// <summary>Turns the view to the flag, or to the whole ship.</summary>
	public static void Look( ShipyardPreview stage, bool atFlag )
	{
		if ( atFlag )
		{
			stage?.FlagView();
		}
		else
		{
			stage?.ResetView();
		}
	}

	/// <summary>Opens a tab.</summary>
	public void Show( CabinTab tab )
	{
		Tab = tab;
		Keyboard = false;
		Purchase.Cancel();
		VictoryEffects.StopPreview();
		(Title, Effect) = (Loadout.Title, Loadout.Effect);
		Moves++;
	}

	/// <summary>Changes the flag with the mouse.</summary>
	public void Draw( FlagDesign design )
	{
		Keyboard = false;
		Edit( design );
	}

	/// <summary>Picks which colour the swatches change.</summary>
	public void PickSlot( int slot )
	{
		Keyboard = false;
		Slot = slot;
	}

	/// <summary>The colour in a place of the flag.</summary>
	public string ColourAt( int slot ) => slot switch
	{
		0 => Draft.First,
		1 => Draft.Second,
		2 => Draft.Third,
		_ => Draft.EmblemColour,
	};

	/// <summary>The flag with another colour in the place being picked.</summary>
	public FlagDesign WithColour( string colour ) => Slot switch
	{
		0 => Draft with { First = colour },
		1 => Draft with { Second = colour },
		2 => Draft with { Third = colour },
		_ => Draft with { EmblemColour = colour },
	};

	/// <summary>A random flag from what the player has.</summary>
	public void Surprise()
	{
		var emblems = Rewards.Of( RewardKind.Emblem ).Where( Loadout.Owns ).Select( r => r.ShortId ).Append( FlagDesign.NoEmblem ).ToList();
		Draw( FlagDesign.Surprise( new DeterministicRng( (ulong)Random.Shared.Next() ), emblems ) );
	}

	/// <summary>Makes the drawn flag the player's flag. False when it can't be.</summary>
	public bool Save()
	{
		if ( Status != FlagStatus.Unsaved )
		{
			return false;
		}

		Loadout.Flag = Draft;
		Draft = _saved = Loadout.Flag;
		return true;
	}

	/// <summary>Goes back to the saved flag.</summary>
	public void Revert() => Draw( _saved );

	/// <summary>Looks at a title or effect (empty for none), and wears it if the player has it. An effect plays.</summary>
	public void Select( string id )
	{
		Purchase.Cancel();
		if ( Tab == CabinTab.Title )
		{
			Title = id;
		}
		else
		{
			Effect = id;
			VictoryEffects.Preview( id ); // plays nothing for "none"
		}

		if ( id.Length == 0 || Loadout.Owns( Rewards.Find( id ) ) )
		{
			Wear();
		}
	}

	/// <summary>Wears what is selected.</summary>
	public void Wear()
	{
		if ( SelectedId == WornId )
		{
			return;
		}

		if ( Tab == CabinTab.Title )
		{
			Loadout.Title = Title;
		}
		else
		{
			Loadout.Effect = Effect;
		}
	}

	/// <summary>Back was pressed. True when the player can go; otherwise the question about the flag opens.</summary>
	public bool TryLeave()
	{
		Leaving = Dirty;
		return !Leaving;
	}

	/// <summary>Stays with the flag.</summary>
	public void Stay() => Leaving = false;

	private void Edit( FlagDesign design )
	{
		if ( design.Emblem != Draft.Emblem )
		{
			Purchase.Cancel();
		}

		Draft = design;
		if ( !Draft.IsNone && !Slots.Contains( Slot ) )
		{
			Slot = 0;
		}
	}

	private bool ReadKeys( ShipyardPreview stage )
	{
		var (dx, dy) = KeyboardNav.ArrowStep();
		var escape = Input.Keyboard.Pressed( "escape" );
		if ( Leaving )
		{
			if ( escape )
			{
				UiSounds.Click();
				Stay();
			}

			return false;
		}

		if ( escape && Purchase.Asked is not null )
		{
			UiSounds.Click();
			Purchase.Cancel();
			return false;
		}

		if ( escape )
		{
			return TryLeave();
		}

		if ( Input.Keyboard.Pressed( "tab" ) )
		{
			UiSounds.Click();
			Show( (CabinTab)(((int)Tab + 1) % 3) );
		}
		else if ( Tab != CabinTab.Flag && dy != 0 )
		{
			UiSounds.Click();
			var ids = Groups.Where( g => !IsFolded( g.Id ) ).SelectMany( g => g.Rewards ).Select( r => r.Id ).Prepend( "" ).ToList();
			Select( Step( ids, SelectedId, dy ) );
			Moves++;
		}
		else if ( Tab == CabinTab.Flag && (dx != 0 || dy != 0) )
		{
			UiSounds.Click();
			Navigate( dx, dy );
			Moves++;
		}
		else if ( Tab == CabinTab.Flag && Dirty && Input.Keyboard.Pressed( "enter" ) )
		{
			Answer( Save() );
		}
		else if ( Input.Keyboard.Pressed( "r" ) )
		{
			UiSounds.Click();
			Look( stage, Tab == CabinTab.Flag );
		}

		var turn = (Input.Keyboard.Down( "q" ) ? 1f : 0f) - (Input.Keyboard.Down( "e" ) ? 1f : 0f);
		if ( turn != 0f && stage.IsValid() )
		{
			stage.Turn( turn * 90f * Time.Delta, 0f );
		}

		return false;
	}

	/// <summary>The sound of something that worked or not.</summary>
	public static void Answer( bool worked )
	{
		if ( worked )
		{
			UiSounds.Click();
		}
		else
		{
			UiSounds.Deny();
		}
	}

	/// <summary>The arrow keys in the flag maker: up and down change the row, left and right what is in it. The first press only shows the row.</summary>
	private void Navigate( int dx, int dy )
	{
		if ( !Keyboard )
		{
			Keyboard = true;
			return;
		}

		var rows = Enum.GetValues<FlagRow>().Where( r => !IsFolded( FoldOf( r ) ) && (r == FlagRow.Pattern || !Draft.IsNone) && (Draft.Emblem != FlagDesign.NoEmblem || r is not (FlagRow.Place or FlagRow.Size)) ).ToList();
		if ( rows.Count == 0 )
		{
			return;
		}

		if ( !rows.Contains( Row ) )
		{
			Row = rows[0]; // its category was folded
			return;
		}

		if ( dy != 0 )
		{
			Row = Step( rows, Row, dy );
			return;
		}

		switch ( Row )
		{
			case FlagRow.Pattern:
				Edit( Draft with { Pattern = Step( FlagDesign.Patterns.Select( p => p.Id ).ToList(), Draft.Pattern, dx ) } );
				break;
			case FlagRow.Slot:
				Slot = Step( Slots, Slot, dx );
				break;
			case FlagRow.Colour:
				Edit( WithColour( Step( FlagDesign.Colours.Select( c => c.Id ).ToList(), ColourAt( Slot ), dx ) ) );
				break;
			case FlagRow.Emblem:
				Edit( Draft with { Emblem = Step( Emblems, Draft.Emblem, dx ) } );
				break;
			case FlagRow.Place:
				Edit( Draft with { AtHoist = !Draft.AtHoist } );
				break;
			case FlagRow.Size:
				Edit( Draft with { Size = Math.Clamp( Draft.Size + (dx * SizeStep), FlagDesign.MinSize, FlagDesign.MaxSize ) } );
				break;
			case FlagRow.Cut:
				Edit( Draft with { Shape = Step( Enum.GetValues<FlagShape>(), Draft.Shape, dx ) } );
				break;
		}
	}

	private static string FoldOf( FlagRow row ) => row switch
	{
		FlagRow.Pattern => PatternFold,
		FlagRow.Slot or FlagRow.Colour => ColourFold,
		FlagRow.Cut => CutFold,
		_ => EmblemFold,
	};

	private static T Step<T>( IReadOnlyList<T> all, T current, int delta ) => all[(Math.Max( 0, all.ToList().IndexOf( current ) ) + delta + all.Count) % all.Count];
}
