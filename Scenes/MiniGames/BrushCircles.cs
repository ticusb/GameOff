using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Clone Hero style brush mini-game: Hit directions as they scroll into the beat zone
/// </summary>
public partial class BrushCircles : Control
{
	[Signal]
	public delegate void MiniGameCompletedEventHandler(float accuracy);

	// === CONFIGURATION ===
	[Export] public int RequiredBeats = 15; // Total beats/notes in the song
	[Export] public float TimeLimit = 30f;
	[Export] public float MinSwipeDistance = 80f;
	[Export] public float ScrollSpeed = 200f; // Pixels per second the notes scroll
	
	// === STATE ===
	private int _notesProcessed = 0; // Total notes hit OR missed (for progress tracking)
	private int _notesHit = 0; // Actual successful hits
	private int _perfectHits = 0;
	private int _totalNotes = 0;
	private float _timeRemaining;
	private bool _isDragging = false;
	private Vector2 _dragStartPos;
	private int _currentBeatIndex = 0;
	
	// === NOTE HIGHWAY ===
	private List<NoteData> _allNotes = new List<NoteData>(); // All notes for the song
	private List<Node2D> _activeNoteVisuals = new List<Node2D>(); // Currently visible note sprites
	private float _beatZoneX = 960f; // X position of the beat zone (center of 1920px screen)
	private float _spawnDistance = 1500f; // How far to the left of beat zone to spawn (off-screen)
	
	// === NODE REFERENCES ===
	private RhythmManager _rhythmManager;
	private ColorRect _brush;
	private Line2D _brushTrail;
	private ColorRect _beatZone;
	private ColorRect _beatIndicator;
	private Label _scoreLabel;
	private Label _instructionsLabel;
	private ProgressBar _progressBar;
	private Node2D _noteContainer; // Container for scrolling notes

	// === NOTE DATA ===
	private class NoteData
	{
		public SwipeDirection Direction;
		public int BeatNumber; // Which beat this note appears on (0-14 for 15 beats)
		public float SpawnTime; // Game time when this note was spawned
		public bool HasBeenHit;
		public Node2D Visual; // The sprite representing this note
	}

	// === ENUMS ===
	public enum SwipeDirection
	{
		None, Up, UpRight, Right, DownRight, Down, DownLeft, Left, UpLeft
	}

	public override void _Ready()
	{
		// Get references
		_rhythmManager = GetNode<RhythmManager>("/root/RhythmManager");
		_brush = GetNodeOrNull<ColorRect>("Brush");
		_brushTrail = GetNodeOrNull<Line2D>("BrushTrail");
		_beatZone = GetNodeOrNull<ColorRect>("BeatZone");
		_beatIndicator = GetNodeOrNull<ColorRect>("BeatIndicator");
		_scoreLabel = GetNodeOrNull<Label>("UI/ScoreLabel");
		_instructionsLabel = GetNodeOrNull<Label>("UI/Instructions");
		_progressBar = GetNodeOrNull<ProgressBar>("UI/ProgressBar");
		_noteContainer = GetNodeOrNull<Node2D>("NoteContainer");

		// Initialize
		_timeRemaining = TimeLimit;
		if (_progressBar != null)
		{
			_progressBar.MaxValue = RequiredBeats;
		}
		Input.MouseMode = Input.MouseModeEnum.Hidden;
		
		// Generate note sequence for the entire song
		GenerateNoteSequence();
		
		// Connect to rhythm
		if (_rhythmManager != null)
		{
			_rhythmManager.Beat += OnBeat;
		}
		
		GD.Print($"🎮 BrushCircles ready! {RequiredBeats} notes to hit!");
	}

	public override void _ExitTree()
	{
		Input.MouseMode = Input.MouseModeEnum.Visible;
		if (_rhythmManager != null)
		{
			_rhythmManager.Beat -= OnBeat;
		}
	}

	public override void _Process(double delta)
	{
		// Update timer
		_timeRemaining -= (float)delta;
		if (_timeRemaining <= 0)
		{
			EndGame();
			return;
		}

		// Update brush position to follow mouse (only when not dragging, otherwise handled in UpdateDrag)
		if (_brush != null && !_isDragging)
		{
			Vector2 mousePos = GetViewport().GetMousePosition();
			_brush.GlobalPosition = mousePos - _brush.Size / 2;
		}

		// Scroll notes toward beat zone
		ScrollNotes((float)delta);
		
		// Check for missed notes (passed the beat zone)
		CheckMissedNotes();
		
		// Fade beat indicator
		FadeBeatIndicator((float)delta);
		
		// Update UI
		UpdateUI();
	}

	public override void _Input(InputEvent @event)
	{
		// Start dragging
		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.Pressed)
			{
				StartDrag(mb.Position);
			}
			else if (_isDragging)
			{
				EndDrag(mb.Position);
			}
		}

		// Track drag movement
		if (@event is InputEventMouseMotion mm && _isDragging)
		{
			UpdateDrag(mm.Position);
		}
	}

	// === NOTE GENERATION ===
	
	private void GenerateNoteSequence()
	{
		// Generate random directions for each beat
		for (int i = 0; i < RequiredBeats; i++)
		{
			_allNotes.Add(new NoteData
			{
				Direction = GetRandomDirection(),
				BeatNumber = i,
				HasBeenHit = false
			});
		}
		
		_totalNotes = _allNotes.Count;
		GD.Print($"📝 Generated {_totalNotes} notes");
	}

	private SwipeDirection GetRandomDirection()
	{
		var directions = new[] {
			SwipeDirection.Up, SwipeDirection.UpRight, SwipeDirection.Right, SwipeDirection.DownRight,
			SwipeDirection.Down, SwipeDirection.DownLeft, SwipeDirection.Left, SwipeDirection.UpLeft
		};
		return directions[GD.Randi() % directions.Length];
	}

	// === NOTE SPAWNING & SCROLLING ===
	
	private void OnBeat()
	{
		// Flash beat indicator
		if (_beatIndicator != null)
		{
			_beatIndicator.Color = new Color(1, 1, 0, 1);
		}
		
		// Spawn the note for THIS beat
		SpawnNoteForCurrentBeat();
		
		_currentBeatIndex++;
	}

	private void SpawnNoteForCurrentBeat()
	{
		if (_noteContainer == null) return;
		
		// Find the note that should spawn on this beat
		foreach (var note in _allNotes)
		{
			if (note.Visual == null && !note.HasBeenHit && note.BeatNumber == _currentBeatIndex)
			{
				SpawnNoteVisual(note);
				break; // Only spawn one note per beat
			}
		}
	}

	private void SpawnNoteVisual(NoteData note)
	{
		// Create visual for the note
		var noteVisual = new Node2D();
		
		// Background
		var bg = new ColorRect();
		bg.Size = new Vector2(80, 80);
		bg.Position = new Vector2(-40, -40);
		bg.Color = new Color(1f, 0.9f, 0.3f, 0.8f);
		noteVisual.AddChild(bg);
		
		// Arrow label
		var label = new Label();
		label.Text = GetArrowText(note.Direction);
		label.Position = new Vector2(-30, -35);
		label.AddThemeFontSizeOverride("font_size", 60);
		label.Modulate = Colors.Black;
		noteVisual.AddChild(label);
		
		// Spawn off-screen to the left
		// All notes spawn at the same X position and scroll right at the same speed
		float startX = -150f; // Off-screen left
		noteVisual.Position = new Vector2(startX, 300); // Y position of note highway
		
		note.Visual = noteVisual;
		note.SpawnTime = Time.GetTicksMsec() / 1000f;
		
		_noteContainer.AddChild(noteVisual);
		_activeNoteVisuals.Add(noteVisual);
		
		GD.Print($"📍 Spawned note {note.BeatNumber}: {note.Direction}");
	}

	private void ScrollNotes(float delta)
	{
		// Move all active notes toward the beat zone (LEFT to RIGHT)
		foreach (var noteVisual in _activeNoteVisuals)
		{
			if (noteVisual != null && IsInstanceValid(noteVisual))
			{
				var pos = noteVisual.Position;
				pos.X += ScrollSpeed * delta; // Move RIGHT
				noteVisual.Position = pos;
				
				// Check if note just left the beat zone without being hit
				CheckIfNoteMissed(noteVisual);
				
				// Highlight if in beat zone
				var bg = noteVisual.GetChild<ColorRect>(0);
				if (bg != null)
				{
					if (IsNoteInBeatZone(noteVisual))
					{
						bg.Color = new Color(0.3f, 1f, 0.3f, 0.9f); // Green in zone
					}
					else
					{
						bg.Color = new Color(1f, 0.9f, 0.3f, 0.8f); // Yellow outside
					}
				}
			}
		}
	}
	
	private void CheckIfNoteMissed(Node2D noteVisual)
	{
		// Check if note just passed the beat zone (missed the window)
		float noteX = noteVisual.Position.X;
		float missThreshold = _beatZoneX + 150f; // Just past the beat zone
		
		// If note passed the miss threshold
		if (noteX > missThreshold)
		{
			// Find the note data
			var noteData = _allNotes.Find(n => n.Visual == noteVisual);
			if (noteData != null && !noteData.HasBeenHit)
			{
				// Mark as missed IMMEDIATELY when it leaves the beat zone
				noteData.HasBeenHit = true;
				_notesProcessed++;
				
				GD.Print($"❌ MISSED note {noteData.BeatNumber}");
				
				// Update progress bar
				if (_progressBar != null)
				{
					_progressBar.Value = _notesProcessed;
				}
				
				// Check if all notes are done
				if (_notesProcessed >= _totalNotes)
				{
					EndGame();
				}
			}
		}
	}

	private bool IsNoteInBeatZone(Node2D noteVisual)
	{
		if (noteVisual == null || _beatZone == null) return false;
		
		float noteX = noteVisual.Position.X;
		float beatZoneCenterX = _beatZoneX;
		float tolerance = 100f; // Pixel tolerance
		
		return Mathf.Abs(noteX - beatZoneCenterX) < tolerance;
	}

	private void CheckMissedNotes()
	{
		// Clean up notes that have scrolled completely off-screen
		for (int i = _activeNoteVisuals.Count - 1; i >= 0; i--)
		{
			var noteVisual = _activeNoteVisuals[i];
			if (noteVisual != null && IsInstanceValid(noteVisual))
			{
				// If note is completely off-screen to the right (cleanup only)
				if (noteVisual.Position.X > 2000f)
				{
					// Just remove the visual (note was already counted as missed in CheckIfNoteMissed)
					noteVisual.QueueFree();
					_activeNoteVisuals.RemoveAt(i);
				}
			}
		}
	}

	// === DRAGGING & SWIPE DETECTION ===
	
	private void StartDrag(Vector2 position)
	{
		_isDragging = true;
		_dragStartPos = position;
		
		// Immediately position brush at mouse location to prevent jump
		if (_brush != null)
		{
			_brush.GlobalPosition = position - _brush.Size / 2;
		}
		
		if (_brushTrail != null)
		{
			_brushTrail.ClearPoints();
			_brushTrail.DefaultColor = Colors.White;
			_brushTrail.Width = 8;
			_brushTrail.AddPoint(position); // Start trail at current position
		}
	}

	private void UpdateDrag(Vector2 position)
	{
		// Immediately update brush position during drag
		if (_brush != null)
		{
			_brush.GlobalPosition = position - _brush.Size / 2;
		}
		
		if (_brushTrail != null)
		{
			_brushTrail.AddPoint(position);
		}
	}

	private void EndDrag(Vector2 endPosition)
	{
		_isDragging = false;
		
		// Check if swipe is long enough
		Vector2 swipeVector = endPosition - _dragStartPos;
		float distance = swipeVector.Length();
		
		if (distance >= MinSwipeDistance)
		{
			SwipeDirection detectedDirection = GetSwipeDirection(swipeVector);
			EvaluateSwipe(detectedDirection);
		}
		
		// Clear trail after a moment
		if (_brushTrail != null)
		{
			GetTree().CreateTimer(0.3f).Timeout += () => 
			{
				if (_brushTrail != null && IsInstanceValid(_brushTrail))
				{
					_brushTrail.ClearPoints();
				}
			};
		}
	}

	private SwipeDirection GetSwipeDirection(Vector2 vector)
	{
		float angle = vector.Angle() * (180f / Mathf.Pi);
		if (angle < 0) angle += 360f;

		// Convert angle to 8 directions
		if (angle >= 337.5f || angle < 22.5f) return SwipeDirection.Right;
		if (angle >= 22.5f && angle < 67.5f) return SwipeDirection.DownRight;
		if (angle >= 67.5f && angle < 112.5f) return SwipeDirection.Down;
		if (angle >= 112.5f && angle < 157.5f) return SwipeDirection.DownLeft;
		if (angle >= 157.5f && angle < 202.5f) return SwipeDirection.Left;
		if (angle >= 202.5f && angle < 247.5f) return SwipeDirection.UpLeft;
		if (angle >= 247.5f && angle < 292.5f) return SwipeDirection.Up;
		if (angle >= 292.5f && angle < 337.5f) return SwipeDirection.UpRight;
		
		return SwipeDirection.None;
	}

	// === SWIPE EVALUATION ===
	
	private void EvaluateSwipe(SwipeDirection detectedDirection)
	{
		// Find the closest note in the beat zone
		NoteData closestNote = null;
		float closestDistance = float.MaxValue;
		
		foreach (var note in _allNotes)
		{
			if (note.Visual != null && !note.HasBeenHit && IsInstanceValid(note.Visual))
			{
				if (IsNoteInBeatZone(note.Visual))
				{
					float dist = Mathf.Abs(note.Visual.Position.X - _beatZoneX);
					if (dist < closestDistance)
					{
						closestDistance = dist;
						closestNote = note;
					}
				}
			}
		}
		
		if (closestNote == null)
		{
			GD.Print("❌ No note in beat zone!");
			return;
		}
		
		// Check if correct direction
		if (detectedDirection != closestNote.Direction)
		{
			GD.Print($"❌ Wrong direction: {detectedDirection} (need {closestNote.Direction})");
			return;
		}
		
		// SUCCESS! Hit the note
		closestNote.HasBeenHit = true;
		_notesHit++; // Successful hit
		_notesProcessed++; // Also count as processed
		
		// Check timing accuracy
		float timingAccuracy = 1.0f - (closestDistance / 100f);
		timingAccuracy = Mathf.Clamp(timingAccuracy, 0.3f, 1.0f);
		
		if (timingAccuracy > 0.8f)
		{
			_perfectHits++;
			GD.Print($"✨ PERFECT! Note {closestNote.BeatNumber}");
		}
		else
		{
			GD.Print($"✓ Good! Note {closestNote.BeatNumber} - Accuracy: {timingAccuracy:F2}");
		}
		
		// Remove note visual
		if (closestNote.Visual != null)
		{
			closestNote.Visual.QueueFree();
			_activeNoteVisuals.Remove(closestNote.Visual);
		}
		
		// Update progress
		if (_progressBar != null)
		{
			_progressBar.Value = _notesProcessed;
		}
		
		// Check if all notes processed
		if (_notesProcessed >= _totalNotes)
		{
			EndGame();
		}
	}

	// === UTILITY ===

	private void FadeBeatIndicator(float delta)
	{
		if (_beatIndicator == null) return;
		
		var color = _beatIndicator.Color;
		color.A = Mathf.Max(0, color.A - delta * 3f);
		_beatIndicator.Color = color;
	}

	private void UpdateUI()
	{
		if (_scoreLabel != null)
		{
			string status = _isDragging ? "🖌️ BRUSHING" : "Click & drag to brush";
			_scoreLabel.Text = $"Notes: {_notesHit}/{_totalNotes} | Perfect: {_perfectHits}\n{status}";
		}
		
		if (_instructionsLabel != null)
		{
			_instructionsLabel.Text = $"Hit the arrows when they reach the GREEN ZONE!\nTime: {_timeRemaining:F1}s";
		}
	}

	private string GetArrowText(SwipeDirection direction)
	{
		return direction switch
		{
			SwipeDirection.Up => "⬆",
			SwipeDirection.UpRight => "↗",
			SwipeDirection.Right => "➡",
			SwipeDirection.DownRight => "↘",
			SwipeDirection.Down => "⬇",
			SwipeDirection.DownLeft => "↙",
			SwipeDirection.Left => "⬅",
			SwipeDirection.UpLeft => "↖",
			_ => "?"
		};
	}

	// === GAME END ===
	
	private void EndGame()
	{
		Input.MouseMode = Input.MouseModeEnum.Visible;
		
		// Calculate final accuracy based on actual successful hits
		float hitRate = _totalNotes > 0 ? (float)_notesHit / _totalNotes : 0f;
		float perfectRate = _totalNotes > 0 ? (float)_perfectHits / _totalNotes : 0f;
		float finalAccuracy = (hitRate + perfectRate) / 2f;
		
		GD.Print($"🎊 Game complete! Hit {_notesHit}/{_totalNotes} notes ({_perfectHits} perfect)");
		GD.Print($"Final accuracy: {finalAccuracy:F2}");
		
		EmitSignal(SignalName.MiniGameCompleted, finalAccuracy);
		
		GetTree().CreateTimer(0.5f).Timeout += QueueFree;
	}
}
