using Godot;

/// <summary>
/// Manages waves, customer tracking, and shop rating
/// Autoload singleton
/// </summary>
public partial class WaveManager : Node
{
	// === SIGNALS ===
	[Signal]
	public delegate void WaveStartedEventHandler(int waveNumber);
	
	[Signal]
	public delegate void WaveCompletedEventHandler(int waveNumber);
	
	[Signal]
	public delegate void RatingChangedEventHandler(float newRating);
	
	[Signal]
	public delegate void GameOverSignalEventHandler();

	// === CONFIGURATION ===
	[Export] public float ShopRating = 5.0f;
	[Export] public int MaxQueueSize = 5;
	
	private const float MinRating = 0.5f;
	private const float MaxRating = 5.0f;
	private const float PerfectServiceBonus = 0.05f;
	private const float AngryExitPenalty = 0.5f;
	private const float QueueOverflowPenalty = 1.0f;

	// === STATE ===
	public int CurrentWave { get; private set; } = 0;
	public int CustomersInWave { get; private set; } = 0;
	public int CustomersServed { get; private set; } = 0;
	public int CustomersActive { get; private set; } = 0;

	private int _consecutiveAngryExits = 0;
	private RhythmManager _rhythmManager;

	public override void _Ready()
	{
		_rhythmManager = GetNode<RhythmManager>("/root/RhythmManager");
		GD.Print("📊 WaveManager ready");
	}

	// === WAVE CONTROL ===

	public void StartNextWave()
	{
		CurrentWave++;
		
		// Calculate customers for this wave
		CustomersInWave = Mathf.CeilToInt(CurrentWave * 1.5f);
		CustomersServed = 0;
		CustomersActive = 0;
		
		// Increase difficulty with BPM
		_rhythmManager.IncreaseBpm(5);
		
		EmitSignal(SignalName.WaveStarted, CurrentWave);
		GD.Print($"🌊 Wave {CurrentWave} started - {CustomersInWave} customers");
	}

	// === CUSTOMER TRACKING ===

	public void CustomerSeated()
	{
		CustomersActive++;
	}

	public void CustomerCompleted(bool wasSuccessful)
	{
		CustomersServed++;
		CustomersActive--;

		if (wasSuccessful)
		{
			_consecutiveAngryExits = 0;
			ModifyRating(PerfectServiceBonus);
		}

		CheckWaveComplete();
	}

	public void CustomerAngryExit()
	{
		CustomersServed++;
		CustomersActive--;
		_consecutiveAngryExits++;

		// Rating penalty
		ModifyRating(-AngryExitPenalty);

		// Extra penalty for streak
		if (_consecutiveAngryExits >= 3)
		{
			ModifyRating(-AngryExitPenalty);
			GD.Print("⚠️ Bad streak! 3 angry exits in a row!");
		}

		CheckWaveComplete();
	}

	public void QueueOverflow()
	{
		ModifyRating(-QueueOverflowPenalty);
		GD.Print("⚠️ Queue overflow penalty!");
	}

	// === RATING SYSTEM ===

	public void ModifyRating(float amount)
	{
		float oldRating = ShopRating;
		ShopRating = Mathf.Clamp(ShopRating + amount, MinRating, MaxRating);
		
		// Only emit if rating actually changed
		if (Mathf.Abs(oldRating - ShopRating) > 0.01f)
		{
			EmitSignal(SignalName.RatingChanged, ShopRating);
			GD.Print($"⭐ Rating: {ShopRating:F1} stars ({amount:+0.0;-0.0})");
		}

		// Check for bankruptcy
		if (ShopRating <= MinRating)
		{
			GameOver();
		}
	}

	public int GetStarCount()
	{
		return Mathf.FloorToInt(ShopRating);
	}

	// === WAVE COMPLETION ===

	private void CheckWaveComplete()
	{
		if (CustomersServed >= CustomersInWave)
		{
			EmitSignal(SignalName.WaveCompleted, CurrentWave);
			GD.Print($"✅ Wave {CurrentWave} complete!");
			
			// Start next wave after brief delay
			GetTree().CreateTimer(2.0).Timeout += StartNextWave;
		}
	}

	private void GameOver()
	{
		EmitSignal(SignalName.GameOverSignal);
		_rhythmManager.StopRhythm();
		GD.Print("💀 BANKRUPT! Game Over");
	}
}
