using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Manages customer waves, spawning, and shop rating
/// Autoload singleton
/// </summary>
public partial class WaveManager : Node
{
	[Signal]
	public delegate void WaveStartedEventHandler(int waveNumber);
	
	[Signal]
	public delegate void WaveCompletedEventHandler(int waveNumber);
	
	[Signal]
	public delegate void RatingChangedEventHandler(float newRating);
	
	[Signal]
	public delegate void GameOverSignalEventHandler();

	// Wave properties
	public int CurrentWave { get; private set; } = 0;
	public int CustomersInWave { get; private set; } = 0;
	public int CustomersServed { get; private set; } = 0;
	public int CustomersActive { get; private set; } = 0;

	// Shop rating (0.5 to 5.0 stars)
	[Export] public float ShopRating = 5.0f;
	private const float MinRating = 0.5f;
	private const float MaxRating = 5.0f;

	// Penalties/Rewards
	private const float PerfectWaveBonus = 0.1f;
	private const float AngryExitPenalty = 0.5f;
	private const float QueueOverflowPenalty = 1.0f;
	
	// Tracking
	private int consecutiveAngryExits = 0;
	private Queue<PackedScene> waitingQueue = new Queue<PackedScene>();
	
	[Export] public int MaxQueueSize = 5;

	private RhythmManager _rhythmManager;

	public override void _Ready()
	{
		_rhythmManager = GetNode<RhythmManager>("/root/RhythmManager");
		GD.Print("WaveManager initialized");
	}

	/// <summary>
	/// Start a new wave of customers
	/// </summary>
	public void StartNextWave()
	{
		CurrentWave++;
		
		// Calculate customers: wave_num * 1.5 (rounded up)
		CustomersInWave = Mathf.CeilToInt(CurrentWave * 1.5f);
		CustomersServed = 0;
		CustomersActive = 0;
		
		// Increase BPM with each wave
		_rhythmManager.IncreaseBpm(5);
		
		EmitSignal(SignalName.WaveStarted, CurrentWave);
		GD.Print($"Wave {CurrentWave} started - {CustomersInWave} customers");
	}

	/// <summary>
	/// Call when a customer sits down
	/// </summary>
	public void CustomerSeated()
	{
		CustomersActive++;
	}

	/// <summary>
	/// Call when customer service is complete
	/// </summary>
	public void CustomerCompleted(bool wasSuccessful)
	{
		CustomersServed++;
		CustomersActive--;

		if (wasSuccessful)
		{
			consecutiveAngryExits = 0;
			// Small rating boost for perfect service
			ModifyRating(PerfectWaveBonus * 0.5f);
		}

		CheckWaveComplete();
	}

	/// <summary>
	/// Customer left angry (timeout or bad service)
	/// </summary>
	public void CustomerAngryExit()
	{
		CustomersServed++;
		CustomersActive--;
		consecutiveAngryExits++;

		// Rating penalty
		ModifyRating(-AngryExitPenalty);

		// Extra penalty for 3 in a row
		if (consecutiveAngryExits >= 3)
		{
			ModifyRating(-AngryExitPenalty);
			GD.Print("⚠️ Bad Vibe Alert! 3 angry exits in a row!");
		}

		CheckWaveComplete();
	}

	/// <summary>
	/// Queue overflow (too many customers waiting)
	/// </summary>
	public void QueueOverflow()
	{
		ModifyRating(-QueueOverflowPenalty);
		GD.Print("Queue overflow! -1.0 rating");
	}

	/// <summary>
	/// Modify the shop rating
	/// </summary>
	public void ModifyRating(float amount)
	{
		float oldRating = ShopRating;
		ShopRating = Mathf.Clamp(ShopRating + amount, MinRating, MaxRating);
		
		if (Mathf.Abs(oldRating - ShopRating) > 0.01f)
		{
			EmitSignal(SignalName.RatingChanged, ShopRating);
			GD.Print($"Rating: {ShopRating:F1} stars ({amount:+0.0;-0.0})");
		}

		// Check for bankruptcy
		if (ShopRating <= MinRating)
		{
			GameOver();
		}
	}

	private void CheckWaveComplete()
	{
		if (CustomersServed >= CustomersInWave)
		{
			EmitSignal(SignalName.WaveCompleted, CurrentWave);
			GD.Print($"Wave {CurrentWave} complete!");
			
			// Small delay, then start next wave
			GetTree().CreateTimer(2.0).Timeout += StartNextWave;
		}
	}

	private void GameOver()
	{
		EmitSignal(SignalName.GameOverSignal);
		_rhythmManager.StopRhythm();
		GD.Print("💀 BANKRUPT! Game Over");
	}

	/// <summary>
	/// Get rating as star count (for UI)
	/// </summary>
	public int GetStarCount()
	{
		return Mathf.FloorToInt(ShopRating);
	}
}
