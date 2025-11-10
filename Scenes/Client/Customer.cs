using Godot;
using System;

/// <summary>
/// Customer with states: Waiting in queue -> Seated -> In service -> Completed
/// </summary>
public partial class Customer : Node2D
{
	[Signal]
	public delegate void PatienceExpiredEventHandler(Customer customer);
	
	[Signal]
	public delegate void ServiceCompletedEventHandler(Customer customer, bool wasSuccessful);
	
	[Signal]
	public delegate void CustomerClickedEventHandler(Customer customer);

	// Customer properties
	[Export] public string CustomerName = "Customer";
	[Export] public float MaxPatience = 60f;
	
	private float _currentPatience;
	private bool _hasLeft = false;

	// Customer states
	public enum CustomerState
	{
		WaitingInQueue,
		WaitingInChair,
		InService,
		Completed
	}
	
	public CustomerState State { get; private set; } = CustomerState.WaitingInQueue;

	// References - made more flexible
	private Label _nameLabel;
	private ProgressBar _patienceBar;
	private ColorRect _visual;
	private Area2D _clickArea;
	private WaveManager _waveManager;

	// Service tracking
	private int _miniGamesCompleted = 0;
	private const int TotalMiniGames = 3;
	private float _serviceQuality = 0f;

	public override void _Ready()
	{
		_waveManager = GetNode<WaveManager>("/root/WaveManager");
		
		// Flexible node finding - works with any ColorRect child
		_nameLabel = GetNode<Label>("NameLabel");
		_patienceBar = GetNode<ProgressBar>("PatienceBar");
		
		// Find ColorRect by type (more flexible)
		foreach (var child in GetChildren())
		{
			if (child is ColorRect rect)
			{
				_visual = rect;
				break;
			}
		}
		
		_clickArea = GetNode<Area2D>("Area2D");

		// Initialize
		_currentPatience = MaxPatience;
		_nameLabel.Text = CustomerName;
		_patienceBar.MaxValue = MaxPatience;
		_patienceBar.Value = _currentPatience;

		// Random bright color
		if (_visual != null)
		{
			_visual.Color = new Color(
				0.3f + GD.Randf() * 0.7f,
				0.3f + GD.Randf() * 0.7f,
				0.3f + GD.Randf() * 0.7f
			);
		}

		// Connect click - make sure Area2D is set to receive input
		if (_clickArea != null)
		{
			_clickArea.InputEvent += OnAreaInputEvent;
			_clickArea.MouseEntered += OnMouseEntered;
			_clickArea.MouseExited += OnMouseExited;
		}
		
		GD.Print($"Customer {CustomerName} ready. State: {State}");
	}

	public override void _Process(double delta)
	{
		if (_hasLeft)
			return;

		// Only drain patience when waiting (not during service)
		if (State == CustomerState.WaitingInQueue || State == CustomerState.WaitingInChair)
		{
			_currentPatience -= (float)delta;
			_patienceBar.Value = _currentPatience;

			// Update patience bar color
			float patiencePercent = _currentPatience / MaxPatience;
			if (patiencePercent < 0.3f)
				_patienceBar.Modulate = Colors.Red;
			else if (patiencePercent < 0.6f)
				_patienceBar.Modulate = Colors.Yellow;
			else
				_patienceBar.Modulate = Colors.Green;

			// Check if patience expired
			if (_currentPatience <= 0)
			{
				OnPatienceExpired();
			}
		}
	}

	public void MoveToQueuePosition(Vector2 targetPosition)
	{
		State = CustomerState.WaitingInQueue;
		
		var tween = CreateTween();
		tween.TweenProperty(this, "position", targetPosition, 0.5f);
		
		_nameLabel.Text = $"{CustomerName} (Waiting)";
		if (_visual != null) _visual.Modulate = Colors.White;
	}

	public void SitInChair(Vector2 chairPosition)
	{
		State = CustomerState.WaitingInChair;
		
		var tween = CreateTween();
		tween.TweenProperty(this, "position", chairPosition, 0.5f);
		
		_nameLabel.Text = $"{CustomerName} (Ready!)";
		if (_visual != null) _visual.Modulate = Colors.LightBlue;
		
		GD.Print($"✅ {CustomerName} seated and ready to be clicked!");
	}

	public void StartService()
	{
		if (_hasLeft || State == CustomerState.InService)
		{
			GD.Print($"Cannot start service for {CustomerName} - State: {State}, HasLeft: {_hasLeft}");
			return;
		}

		if (State != CustomerState.WaitingInChair)
		{
			GD.Print($"⚠️ {CustomerName} must be in chair first! Current state: {State}");
			return;
		}

		State = CustomerState.InService;
		_nameLabel.Text = $"{CustomerName} (Serving)";
		if (_visual != null) _visual.Modulate = Colors.Orange;
		
		GD.Print($"🎮 Started serving {CustomerName} - Patience PAUSED at {_currentPatience:F1}s");

		EmitSignal(SignalName.CustomerClicked, this);
	}

	public void CompleteMiniGame(float accuracy)
	{
		if (!IsInService() || _hasLeft)
		{
			GD.Print($"Cannot complete minigame - State: {State}, HasLeft: {_hasLeft}");
			return;
		}

		_miniGamesCompleted++;
		_serviceQuality += accuracy;

		GD.Print($"✅ Mini-game {_miniGamesCompleted}/{TotalMiniGames} - Accuracy: {accuracy:F2}");

		if (_miniGamesCompleted >= TotalMiniGames)
		{
			float avgQuality = _serviceQuality / TotalMiniGames;
			bool wasSuccessful = avgQuality >= 0.5f;
			
			CompleteService(wasSuccessful, avgQuality);
		}
	}

	private void CompleteService(bool wasSuccessful, float quality)
	{
		if (_hasLeft) return;

		State = CustomerState.Completed;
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

	private void OnPatienceExpired()
	{
		if (_hasLeft) return;

		_hasLeft = true;
		GD.Print($"⏰ {CustomerName} left angry (patience expired at state: {State})!");
		
		if (_visual != null) _visual.Modulate = Colors.DarkRed;
		_nameLabel.Text = $"{CustomerName} 💢";
		
		_waveManager.CustomerAngryExit();
		EmitSignal(SignalName.PatienceExpired, this);

		GetTree().CreateTimer(1.0f).Timeout += QueueFree;
	}

	private void OnMouseEntered()
	{
		if (State == CustomerState.WaitingInChair)
		{
			// Highlight when hoverable
			if (_visual != null) _visual.Modulate = Colors.LightGreen;
		}
	}

	private void OnMouseExited()
	{
		if (State == CustomerState.WaitingInChair)
		{
			if (_visual != null) _visual.Modulate = Colors.LightBlue;
		}
	}

	private void OnAreaInputEvent(Node viewport, InputEvent @event, long shapeIdx)
	{
		if (@event is InputEventMouseButton mouseEvent && 
			mouseEvent.Pressed && 
			mouseEvent.ButtonIndex == MouseButton.Left)
		{
			GD.Print($"🖱️ Mouse clicked on {CustomerName}! State: {State}");
			
			if (State == CustomerState.WaitingInChair)
			{
				StartService();
			}
			else if (State == CustomerState.WaitingInQueue)
			{
				GD.Print($"❌ {CustomerName} is still in queue - wait for seating!");
			}
			else if (State == CustomerState.InService)
			{
				GD.Print($"⏳ {CustomerName} is already being served!");
			}
		}
	}

	public bool IsInService() => State == CustomerState.InService;
	public bool IsWaiting() => State == CustomerState.WaitingInQueue || State == CustomerState.WaitingInChair;
	public bool CanStartService() => State == CustomerState.WaitingInChair;
}
