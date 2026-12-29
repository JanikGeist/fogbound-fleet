using Schiffe.Core.Ai;
using Schiffe.Core.Fairness;
using Schiffe.Core.Fleets;
using Schiffe.Core.Grid;
using Schiffe.Core.Match;
using Schiffe.Core.Online;
using Schiffe.Core.Rules;
using Schiffe.Core.Util;

namespace Schiffe.Core.Tests;

/// <summary>Two <see cref="OnlineSession"/>s wired back to back through an in-memory transport (messages go through the codec).</summary>
internal sealed class Link
{
	public readonly ManualClock Clock = new();
	public readonly OnlineSession Host;
	public readonly OnlineSession Guest;
	public readonly RuleSet Rules;
	public readonly GridShape Grid;
	public readonly List<(int From, OnlineMessage Message)> Sent = new();
	public readonly List<OnlineEvent>[] Events = { new(), new() };

	/// <summary>Sees every message before delivery; return null to drop it.</summary>
	public Func<int, OnlineMessage, OnlineMessage?>? Filter;

	public Link( RuleSet rules, string mapId, string matchId = "match-1", ulong seed = 1, ulong randomSeed = 100 )
	{
		Rules = rules;
		Grid = MapPresets.ById( mapId )!;
		var config = new MatchConfigMessage( matchId, mapId, rules, seed );
		Host = OnlineSession.CreateHost( config, Clock, new DeterministicByteSource( randomSeed, 1 ) );
		Guest = OnlineSession.CreateGuest( Clock, new DeterministicByteSource( randomSeed, 2 ) );
	}

	public OnlineSession this[int seat] => seat == 0 ? Host : Guest;

	public void Begin()
	{
		Host.Begin();
		Guest.Begin();
		Pump();
	}

	public void Pump()
	{
		for ( var round = 0; round < 10000; round++ )
		{
			var any = false;
			for ( var seat = 0; seat < 2; seat++ )
			{
				var from = this[seat];
				foreach ( var m in from.DrainOutbox() )
				{
					any = true;
					Sent.Add( (seat, m) );
					var delivered = Filter is null ? m : Filter( seat, m );
					if ( delivered is not null )
					{
						this[1 - seat].ReceiveBytes( MessageCodec.Encode( delivered ) );
					}
				}

				Events[seat].AddRange( from.DrainEvents() );
			}

			if ( !any )
			{
				return;
			}
		}

		throw new InvalidOperationException( "message storm" );
	}

	/// <summary>Advances time in 1 s steps, ticking both sessions and pumping after each.</summary>
	public void Advance( double seconds, bool tickHost = true, bool tickGuest = true )
	{
		for ( var t = 0.0; t < seconds; t += 1 )
		{
			Clock.Advance( Math.Min( 1, seconds - t ) );
			if ( tickHost )
			{
				Host.Tick();
			}

			if ( tickGuest )
			{
				Guest.Tick();
			}

			Pump();
		}
	}

	public bool Done => Host.Result is not null && Guest.Result is not null;

	public void PlaceBoth( ulong seed = 5 )
	{
		for ( var seat = 0; seat < 2; seat++ )
		{
			Place( seat, seed + (ulong)seat );
		}
	}

	/// <summary>Places and commits a random fleet with these ships (null: the standard fleet).</summary>
	public Fleet Place( int seat, ulong seed, List<ShipClassDef>? ships = null )
	{
		var rng = new DeterministicRng( seed );
		Assert.IsTrue( RandomPlacer.TryPlace( Grid, Rules, rng, out var fleet, ships: ships ) );
		Assert.IsTrue( this[seat].SubmitFleet( fleet, AiEmplacements.Place( Grid, Rules, c => fleet.ShipIndexAt( c ) >= 0, rng ) ) );
		Pump();
		return fleet;
	}

	/// <summary>One round of the local players' decisions: fire if it's our turn. Returns whether anyone fired.</summary>
	public bool PlayOnce( IAiStrategy?[] ai, DeterministicRng[] rng )
	{
		var fired = false;
		for ( var seat = 0; seat < 2; seat++ )
		{
			var s = this[seat];
			if ( ai[seat] is null || s.Phase != OnlineSessionPhase.Battle || s.Match!.Step != BattleStep.AwaitingShot || s.Match.CurrentSeat != seat )
			{
				continue;
			}

			if ( s.Match.CounterTargets is { } battery )
			{
				fired |= s.TryFire( battery ).IsAccepted;
				Pump();
				continue;
			}

			var board = s.Match.TargetBoardOf( seat );
			if ( s.AvailableOrders is { Count: > 0 } available && ai[seat]!.ChooseOrder( board, Rules, available, rng[seat] ) is { } order )
			{
				fired |= s.TryOrder( order ).IsAccepted;
				Pump();
				continue;
			}

			var n = Math.Min( s.Match.ShotsRequired, board.Count( CellState.Unknown ) );
			IReadOnlyList<Coord> targets = n == 1
				? new[] { ai[seat]!.ChooseTarget( board, Rules, rng[seat] ) }
				: ai[seat]!.ChooseSalvo( board, Rules, rng[seat], n );
			if ( s.TryFire( targets ).IsAccepted )
			{
				fired = true;
			}

			Pump();
		}

		return fired;
	}

	/// <summary>Begin, place both fleets and play with AIs until <paramref name="stop"/> (default: both sessions finished).</summary>
	public void RunToEnd( AiDifficulty a = AiDifficulty.Normal, AiDifficulty b = AiDifficulty.Normal, Func<bool>? stop = null, bool begin = true, bool place = true )
	{
		if ( begin )
		{
			Begin();
		}

		if ( place )
		{
			PlaceBoth();
		}

		var ai = new IAiStrategy?[] { AiFactory.Create( a ), AiFactory.Create( b ) };
		var rng = new[] { new DeterministicRng( 1 ), new DeterministicRng( 2 ) };
		stop ??= () => Done;
		for ( var i = 0; i < 2000 && !stop(); i++ )
		{
			PlayOnce( ai, rng );
		}

		Assert.IsTrue( stop(), "match did not reach the stop condition" );
	}
}
