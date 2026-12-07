using ChickenGunRun.Core;

namespace ChickenGunRun.Vision;

/// <summary>
/// Единая точка ввода для игры: жесты с камеры или клавиши (режим клавиатуры).
/// Жест считается показанным, если держится стабильно несколько кадров подряд.
/// Для каждого жеста запоминаем момент, когда он появился: так нельзя пройти
/// все прыжки, просто держа ✌ всю игру. Жест надо показать заново.
/// </summary>
public sealed class GestureInput
{
    readonly CameraService _camera;
    readonly Dictionary<Gesture, double> _shownSince = new();
    readonly Dictionary<Gesture, double> _keyDown = new();
    readonly Queue<Gesture[]> _history = new();
    VisionSnapshot _lastSnap;

    public bool KeyboardMode { get; set; }
    public bool SimulateNoPlayer { get; set; }
    public bool SimulateNoHands { get; set; }

    public bool CameraAvailable => _camera?.Started == true;
    public VisionSnapshot Vision => _lastSnap ?? new VisionSnapshot();

    public GestureInput(CameraService camera) => _camera = camera;

    public void KeyDown(Keys k, double now)
    {
        var g = Gestures.FromKey(k);
        if (g != Gesture.None && !_keyDown.ContainsKey(g)) _keyDown[g] = now;
    }

    public void KeyUp(Keys k)
    {
        var g = Gestures.FromKey(k);
        if (g != Gesture.None) _keyDown.Remove(g);
    }

    /// <summary>Обновляется каждый кадр игры. now: игровое время в секундах.</summary>
    public void Update(double now)
    {
        HashSet<Gesture> current;
        if (KeyboardMode || !CameraAvailable)
        {
            current = _keyDown.Keys.ToHashSet();
            foreach (var g in current) if (!_shownSince.ContainsKey(g)) _shownSince[g] = _keyDown[g];
        }
        else
        {
            var snap = _camera.Snapshot;
            if (!ReferenceEquals(snap, _lastSnap))
            {
                _history.Enqueue(snap.HandGestures);
                while (_history.Count > 4) _history.Dequeue();
            }
            _lastSnap = snap;
            // Стабильный жест: встречается минимум в 2 из последних 4 обработанных кадров
            current = _history.SelectMany(h => h.Distinct())
                .GroupBy(g => g).Where(g => g.Key != Gesture.None && g.Count() >= Math.Min(2, _history.Count))
                .Select(g => g.Key).ToHashSet();
            // клавиши работают и в режиме камеры: запасной вариант, если жест не распознаётся
            foreach (var (g, t) in _keyDown) { current.Add(g); if (!_shownSince.ContainsKey(g)) _shownSince[g] = t; }
        }

        foreach (var g in _shownSince.Keys.ToList())
            if (!current.Contains(g)) _shownSince.Remove(g);
        foreach (var g in current)
            if (!_shownSince.ContainsKey(g)) _shownSince[g] = now;
    }

    public IReadOnlyCollection<Gesture> Current => _shownSince.Keys;

    /// <summary>Жест показан и появился не раньше, чем since. Возвращает момент появления.</summary>
    public bool ShownAfter(Gesture g, double since, out double at)
    {
        at = 0;
        if (!_shownSince.TryGetValue(g, out var t) || t < since) return false;
        at = t;
        return true;
    }

    public bool IsShown(Gesture g) => _shownSince.ContainsKey(g);

    /// <summary>Игрок перед камерой? В режиме клавиатуры всегда да (кроме симуляции F3).</summary>
    public bool PlayerVisible => SimulateNoPlayer ? false
        : (KeyboardMode || !CameraAvailable) || Vision.PlayerVisible;

    public bool HandsVisible => SimulateNoHands ? false
        : (KeyboardMode || !CameraAvailable) || Vision.Hands > 0;
}
