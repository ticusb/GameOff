using Godot;

/// <summary>
/// Core rhythm system - provides beat timing for the entire game
/// Autoload singleton
/// </summary>
public partial class RhythmManager : Node
{
	// === SIGNALS ===
	[Signal]
	public delegate void BeatEventHandler();
	
	[Signal]
	public delegate void MeasureEventHandler();
	
	[Signal]
	public delegate void BpmChangedEventHandler(int newBpm);

	// === CONFIGURATION ===
	[Export] public int StartingBpm = 60;

	// === STATE ===
	public int CurrentBpm { get; private set; }
	public float BeatInterval { get; private set; }
	public float TimeSinceLastBeat { get; private set; }
	public int CurrentBeat { get; private set; }
	public bool IsPlaying { get; private set; }

	// === AUDIO ===
	private AudioStreamPlayer _audioPlayer;

	public override void _Ready()
	{
		_audioPlayer = new AudioStreamPlayer();
		AddChild(_audioPlayer);
		
		CurrentBpm = StartingBpm;
		CalculateBeatInterval();
		
		GD.Print($"🎵 RhythmManager ready - BPM: {CurrentBpm}");
	}

	public override void _Process(double delta)
	{
		if (!IsPlaying) return;

		TimeSinceLastBeat += (float)delta;

		// Trigger beat when interval passes
		if (TimeSinceLastBeat >= BeatInterval)
		{
			TimeSinceLastBeat -= BeatInterval;
			TriggerBeat();
		}
	}

	// === PLAYBACK CONTROL ===

	public void StartRhythm()
	{
		IsPlaying = true;
		CurrentBeat = 0;
		TimeSinceLastBeat = 0f;
		GD.Print("🎵 Rhythm started!");
	}

	public void StopRhythm()
	{
		IsPlaying = false;
		GD.Print("🎵 Rhythm stopped");
	}

	// === BPM CONTROL ===

	public void SetBpm(int newBpm)
	{
		CurrentBpm = newBpm;
		CalculateBeatInterval();
		EmitSignal(SignalName.BpmChanged, newBpm);
		GD.Print($"♪ BPM changed to: {newBpm}");
	}

	public void IncreaseBpm(int amount = 5)
	{
		SetBpm(CurrentBpm + amount);
	}

	private void CalculateBeatInterval()
	{
		// Convert BPM to seconds per beat
		BeatInterval = 60f / CurrentBpm;
	}

	// === BEAT HANDLING ===

	private void TriggerBeat()
	{
		CurrentBeat++;
		EmitSignal(SignalName.Beat);

		// Every 4 beats is a measure
		if (CurrentBeat % 4 == 0)
		{
			EmitSignal(SignalName.Measure);
		}
	}

	// === TIMING HELPERS ===

	/// <summary>
	/// Check if an action is "on beat" within a timing window
	/// </summary>
	/// <param name="tolerance">Fraction of beat interval (0.15 = 15% window)</param>
	public bool IsActionOnBeat(float tolerance = 0.15f)
	{
		float normalizedTime = TimeSinceLastBeat / BeatInterval;
		
		// Close to start of beat (just after) or end of beat (just before next)
		return normalizedTime < tolerance || normalizedTime > (1f - tolerance);
	}

	/// <summary>
	/// Get timing accuracy (1.0 = perfect, 0.0 = worst)
	/// </summary>
	public float GetTimingAccuracy()
	{
		float normalizedTime = TimeSinceLastBeat / BeatInterval;
		
		// Distance from nearest beat (0 or 1)
		float distanceFromBeat = Mathf.Min(normalizedTime, 1f - normalizedTime);
		
		// Convert to accuracy score (closer = higher)
		return 1f - (distanceFromBeat * 2f);
	}

	// === MUSIC PLAYBACK ===

	public void PlayMusic(AudioStream musicStream)
	{
		_audioPlayer.Stream = musicStream;
		_audioPlayer.Play();
	}

	public void StopMusic()
	{
		_audioPlayer.Stop();
	}
}
