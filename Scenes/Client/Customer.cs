using Godot;
using System;

/// <summary>
/// Customer that waits in queue, sits in chair, gets served, and leaves
/// </summary>
public partial class Customer : Node2D
{
	// === SIGNALS ===
	[Signal]
	public delegate void PatienceExpiredEventHandler(Customer customer);
	
	[Signal]
	public delegate void ServiceCompletedEventHandler(Customer customer, bool wasSuccessful);
	
	[Signal]
	public delegate void CustomerClickedEventHandler(Customer customer);

	// === CONFIGURATION ===
	[Export] public string CustomerName = "Customer";
	[Export] public float MaxPatience = 60f;
	
	// === STATE ===
	public enum State { WaitingInQueue, WaitingInChair, InService, Completed }
	public State CurrentState { get; private set; } = State.WaitingInQueue;
	
	private float _currentPatience;
	private int _miniGamesCompleted = 0;
	private float _totalQuality = 0f;
	private bool _hasLeft = false;
	
	private const int RequiredMiniGames = 3;

	// === NODE REFERENCES ===
	private Label _nameLabel;
	private ProgressBar _patienceBar;
	private ColorRect _visual;
	private Area2D _clickArea;
	private WaveManager _waveManager;

	public override void _Ready()
	{
		// Get references
		_waveManager = GetNode<WaveManager>("/root/WaveManager");
		_nameLabel = GetNode<Label>("NameLabel");
		_patienceBar = GetNode<ProgressBar>("PatienceBar");
		_clickArea = GetNode<Area2D>("Area2D");
		
		// Find ColorRect visual
		foreach (var child in GetChildren())
		{
			if (child is ColorRect rect)
			{
				_visual = rect;
				break;
			}
		}

		// Initialize
		_currentPatience = MaxPatience;
		_nameLabel.Text = CustomerName;
		_patienceBar.MaxValue = MaxPatience;
		_patienceBar.Value = _currentPatience;

		// Random color
		if (_visual != null)
		{
			_visual.Color = new Color(
				0.3f + GD.Randf() * 0.7f,
				0.3f + GD.Randf() * 0.7f,
				0.3f + GD.Randf() * 0.7f
			);
		}

		// Connect input
		if (_clickArea != null)
		{
			_clickArea.InputEvent += OnAreaInputEvent;
			_clickArea.MouseEntered += OnMouseEntered;
			_clickArea.MouseExited += OnMouseExited;
		}
	}

	public override void _Process(double delta)
	{
		if (_hasLeft) return;

		// Only drain patience when waiting (not during service)
		if (CurrentState == State.WaitingInQueue || CurrentState == State.WaitingInChair)
		{
			_currentPatience -= (float)delta;
			_patienceBar.Value = _currentPatience;

			// Update patience bar color
			UpdatePatienceBarColor();

			// Check if patience expired
			if (_currentPatience <= 0)
			{
				LeaveAngry();
			}
		}
	}

	// === STATE TRANSITIONS ===

	public void MoveToQueuePosition(Vector2 targetPosition)
	{
		CurrentState = State.WaitingInQueue;
		
		var tween = CreateTween();
		tween.TweenProperty(this, "position", targetPosition, 0.5f);
		
		_nameLabel.Text = $"{CustomerName} (Waiting)";
		if (_visual != null) _visual.Modulate = Colors.White;
	}

	public void SitInChair(Vector2 chairPosition)
	{
		CurrentState = State.WaitingInChair;
		
		var tween = CreateTween();
		tween.TweenProperty(this, "position", chairPosition, 0.5f);
		
		_nameLabel.Text = $"{CustomerName} (Ready!)";
		if (_visual != null) _visual.Modulate = Colors.LightBlue;
		
		GD.Print($"💺 {CustomerName} seated - click to serve!");
	}

	public void StartService()
	{
		if (_hasLeft || CurrentState != State.WaitingInChair)
		{
			GD.Print($"⚠️ Cannot start service for {CustomerName}");
			return;
		}

		CurrentState = State.InService;
		_nameLabel.Text = $"{CustomerName} (Serving)";
		if (_visual != null) _visual.Modulate = Colors.Orange;
		
		GD.Print($"🎮 Started serving {CustomerName}");
		EmitSignal(SignalName.CustomerClicked, this);
	}

	public void CompleteMiniGame(float accuracy)
	{
		if (CurrentState != State.InService || _hasLeft) return;

		_miniGamesCompleted++;
		_totalQuality += accuracy;

		GD.Print($"✅ Mini-game {_miniGamesCompleted}/{RequiredMiniGames} - Accuracy: {accuracy:F2}");

		// Check if all mini-games complete
		if (_miniGamesCompleted >= RequiredMiniGames)
		{
			float avgQuality = _totalQuality / RequiredMiniGames;
			bool success = avgQuality >= 0.5f;
			FinishService(success, avgQuality);
		}
	}

	private void FinishService(bool wasSuccessful, float quality)
	{
		if (_hasLeft) return;

		CurrentState = State.Completed;
		_hasLeft = true;

		if (wasSuccessful)
		{
			GD.Print($"✅ {CustomerName} satisfied! Quality: {quality:F2}");
			if (_visual != null) _visual.Modulate = Colors.Green;
			_nameLabel.Text = $"{CustomerName} 😊";
			_waveManager.CustomerCompleted(true);
		}
		else
		{
			GD.Print($"❌ {CustomerName} disappointed! Quality: {quality:F2}");
			if (_visual != null) _visual.Modulate = Colors.Red;
			_nameLabel.Text = $"{CustomerName} 😠";
			_waveManager.CustomerAngryExit();
		}

		EmitSignal(SignalName.ServiceCompleted, this, wasSuccessful);

		// Exit animation
		var tween = CreateTween();
		tween.TweenProperty(this, "position", new Vector2(200, 400), 1.0f);
		tween.Finished += QueueFree;
	}

	private void LeaveAngry()
	{
		if (_hasLeft) return;

		_hasLeft = true;
		GD.Print($"⏰ {CustomerName} left angry (patience expired)!");
		
		if (_visual != null) _visual.Modulate = Colors.DarkRed;
		_nameLabel.Text = $"{CustomerName} 💢";
		
		_waveManager.CustomerAngryExit();
		EmitSignal(SignalName.PatienceExpired, this);

		GetTree().CreateTimer(1.0f).Timeout += QueueFree;
	}

	// === UI UPDATES ===

	private void UpdatePatienceBarColor()
	{
		float percent = _currentPatience / MaxPatience;
		
		if (percent < 0.3f)
			_patienceBar.Modulate = Colors.Red;
		else if (percent < 0.6f)
			_patienceBar.Modulate = Colors.Yellow;
		else
			_patienceBar.Modulate = Colors.Green;
	}

	// === INPUT HANDLING ===

	private void OnMouseEntered()
	{
		if (CurrentState == State.WaitingInChair && _visual != null)
		{
			_visual.Modulate = Colors.LightGreen;
		}
	}

	private void OnMouseExited()
	{
		if (CurrentState == State.WaitingInChair && _visual != null)
		{
			_visual.Modulate = Colors.LightBlue;
		}
	}

	private void OnAreaInputEvent(Node viewport, InputEvent @event, long shapeIdx)
	{
		if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
		{
			GD.Print($"🖱️ Clicked {CustomerName} - State: {CurrentState}");
			
			if (CurrentState == State.WaitingInChair)
			{
				StartService();
			}
		}
	}

	// === QUERY METHODS ===

	public bool IsInService() => CurrentState == State.InService;
	public bool IsWaiting() => CurrentState == State.WaitingInQueue || CurrentState == State.WaitingInChair;
	public bool CanStartService() => CurrentState == State.WaitingInChair;
}
