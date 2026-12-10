using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>Everything the player can press, so keys can be rebound and a controller works too.</summary>
public enum GameAction
{
    Forward, Back, Left, Right, Jump, Sprint,
    Fire, Aim, Reload, Gun, Baton,
    Interact, Use, Map, Progress, Squad, Ping, Brake,
}

/// <summary>
/// One place for game input: rebindable keys (Settings > Controls, saved in PlayerPrefs) plus an Xbox /
/// PlayStation style controller for playing (menus still use the mouse).
///
/// Controller: left stick move, right stick look, RT fire / gas, LT aim / brake-reverse, A jump /
/// handbrake, X interact, Y stim / siren, B reload, L3 sprint, R3 ping, LB/RB or D-pad left/right
/// switch weapon, D-pad up progress, D-pad down squad, View map, Menu pause.
/// </summary>
public static class GameInput
{
    private static readonly KeyCode[] Defaults =
    {
        KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.Space, KeyCode.LeftShift,
        KeyCode.Mouse0, KeyCode.Mouse1, KeyCode.R, KeyCode.Alpha1, KeyCode.Alpha2,
        KeyCode.E, KeyCode.Q, KeyCode.Tab, KeyCode.C, KeyCode.P, KeyCode.Mouse2, KeyCode.Space,
    };

    public static readonly string[] Names =
    {
        "Move Forward", "Move Back", "Move Left", "Move Right", "Jump", "Sprint / Car Boost",
        "Shoot / Swing", "Aim / Block", "Reload", "Pistol", "Baton",
        "Interact / Enter Car", "Stim / Siren", "Map", "Progress", "Squad List", "Ping", "Handbrake",
    };

    public static int Count => Defaults.Length;

    private static KeyCode[] keys;

    public static KeyCode Key(GameAction a)
    {
        Load();
        return keys[(int)a];
    }

    private static void Load()
    {
        if (keys != null) return;
        keys = new KeyCode[Defaults.Length];
        for (int i = 0; i < keys.Length; i++)
            keys[i] = (KeyCode)PlayerPrefs.GetInt("Bind." + (GameAction)i, (int)Defaults[i]);
    }

    public static void Rebind(GameAction a, KeyCode key)
    {
        Load();
        keys[(int)a] = key;
        PlayerPrefs.SetInt("Bind." + a, (int)key);
        PlayerPrefs.Save();
    }

    public static void ResetAll()
    {
        Load();
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = Defaults[i];
            PlayerPrefs.DeleteKey("Bind." + (GameAction)i);
        }
        PlayerPrefs.Save();
    }

    // ---------------------------------------------------------------- Buttons

    public static bool Down(GameAction a) => Input.GetKeyDown(Key(a)) || PadDown(a);
    public static bool Held(GameAction a) => Input.GetKey(Key(a)) || PadHeld(a);
    public static bool Up(GameAction a) => Input.GetKeyUp(Key(a)) || PadUp(a);

    /// <summary>Strafe (-1..1): keys or the left stick.</summary>
    public static float MoveX => Mathf.Clamp(KeyAxis(GameAction.Left, GameAction.Right) + Stick(Pad?.leftStick.x.ReadValue() ?? 0f), -1f, 1f);
    /// <summary>Forward/back (-1..1): keys or the left stick.</summary>
    public static float MoveZ => Mathf.Clamp(KeyAxis(GameAction.Back, GameAction.Forward) + Stick(Pad?.leftStick.y.ReadValue() ?? 0f), -1f, 1f);
    /// <summary>Car gas/reverse: keys, or the triggers (RT gas, LT brake/reverse).</summary>
    public static float Throttle
    {
        get
        {
            float pad = Pad != null ? Pad.rightTrigger.ReadValue() - Pad.leftTrigger.ReadValue() : 0f;
            return Mathf.Clamp(KeyAxis(GameAction.Back, GameAction.Forward) + pad, -1f, 1f);
        }
    }
    /// <summary>Car steering: keys or the left stick.</summary>
    public static float Steer => MoveX;

    /// <summary>Right stick (dead zone applied), for looking around.</summary>
    public static Vector2 PadLook
    {
        get
        {
            if (Pad == null) return Vector2.zero;
            Vector2 v = Pad.rightStick.ReadValue();
            return v.magnitude < 0.15f ? Vector2.zero : v;
        }
    }

    /// <summary>Was the controller used more recently than the keyboard and mouse? (for button prompts)</summary>
    public static bool UsingGamepad
    {
        get
        {
            if (lastCheck != Time.frameCount)
            {
                lastCheck = Time.frameCount;
                Gamepad pad = Pad;
                if (pad != null && (pad.wasUpdatedThisFrame && (AnyPadButton(pad) || pad.leftStick.ReadValue().magnitude > 0.4f || pad.rightStick.ReadValue().magnitude > 0.4f)))
                    usingPad = true;
                else if (Input.anyKeyDown || (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 4f))
                    usingPad = false;
            }
            return usingPad;
        }
    }
    private static bool usingPad;
    private static int lastCheck = -1;

    /// <summary>The key (or controller button) to show in prompts: "E", "TAB", "LMB", "X"...</summary>
    public static string Label(GameAction a) => UsingGamepad && PadButton(a) != null ? PadLabel(a) : KeyLabel(Key(a));

    public static string KeyLabel(KeyCode k)
    {
        switch (k)
        {
            case KeyCode.Mouse0: return "LMB";
            case KeyCode.Mouse1: return "RMB";
            case KeyCode.Mouse2: return "MMB";
            case KeyCode.LeftShift: case KeyCode.RightShift: return "SHIFT";
            case KeyCode.LeftControl: case KeyCode.RightControl: return "CTRL";
            case KeyCode.LeftAlt: case KeyCode.RightAlt: return "ALT";
            case KeyCode.Space: return "SPACE";
            case KeyCode.Return: return "ENTER";
            case KeyCode.Escape: return "ESC";
            case KeyCode.None: return "-";
        }
        string s = k.ToString();
        if (s.StartsWith("Alpha")) return s.Substring(5);
        if (s.StartsWith("Keypad")) return "NUM " + s.Substring(6);
        return s.ToUpperInvariant();
    }

    // ---------------------------------------------------------------- Controller

    private static Gamepad Pad => Gamepad.current;

    // Arrow keys always work for moving and driving too, alongside the bound keys
    private static float KeyAxis(GameAction negative, GameAction positive) =>
        (Input.GetKey(Key(positive)) || Input.GetKey(Arrow(positive)) ? 1f : 0f) - (Input.GetKey(Key(negative)) || Input.GetKey(Arrow(negative)) ? 1f : 0f);

    private static KeyCode Arrow(GameAction a) =>
        a == GameAction.Forward ? KeyCode.UpArrow : a == GameAction.Back ? KeyCode.DownArrow
        : a == GameAction.Left ? KeyCode.LeftArrow : a == GameAction.Right ? KeyCode.RightArrow : KeyCode.None;

    private static float Stick(float v) => Mathf.Abs(v) < 0.15f ? 0f : v;

    private static ButtonControl PadButton(GameAction a)
    {
        Gamepad p = Pad;
        if (p == null) return null;
        switch (a)
        {
            case GameAction.Jump: case GameAction.Brake: return p.buttonSouth;
            case GameAction.Interact: return p.buttonWest;
            case GameAction.Use: return p.buttonNorth;
            case GameAction.Reload: return p.buttonEast;
            case GameAction.Sprint: return p.leftStickButton;
            case GameAction.Ping: return p.rightStickButton;
            case GameAction.Fire: return p.rightTrigger;
            case GameAction.Aim: return p.leftTrigger;
            case GameAction.Gun: return p.dpad.left;
            case GameAction.Baton: return p.dpad.right;
            case GameAction.Progress: return p.dpad.up;
            case GameAction.Squad: return p.dpad.down;
            case GameAction.Map: return p.selectButton;
            default: return null; // movement is on the stick
        }
    }

    private static string PadLabel(GameAction a)
    {
        switch (a)
        {
            case GameAction.Jump: case GameAction.Brake: return "A";
            case GameAction.Interact: return "X";
            case GameAction.Use: return "Y";
            case GameAction.Reload: return "B";
            case GameAction.Sprint: return "L3";
            case GameAction.Ping: return "R3";
            case GameAction.Fire: return "RT";
            case GameAction.Aim: return "LT";
            case GameAction.Gun: return "D-LEFT";
            case GameAction.Baton: return "D-RIGHT";
            case GameAction.Progress: return "D-UP";
            case GameAction.Squad: return "D-DOWN";
            case GameAction.Map: return "VIEW";
            default: return "";
        }
    }

    private static bool PadDown(GameAction a) { ButtonControl b = PadButton(a); return b != null && b.wasPressedThisFrame; }
    private static bool PadHeld(GameAction a) { ButtonControl b = PadButton(a); return b != null && b.isPressed; }
    private static bool PadUp(GameAction a) { ButtonControl b = PadButton(a); return b != null && b.wasReleasedThisFrame; }

    /// <summary>Shoulder buttons cycle weapons (like the mouse wheel): +1 RB, -1 LB, 0 none.</summary>
    public static int WeaponCycle
    {
        get
        {
            Gamepad p = Pad;
            if (p == null) return 0;
            if (p.rightShoulder.wasPressedThisFrame) return 1;
            if (p.leftShoulder.wasPressedThisFrame) return -1;
            return 0;
        }
    }

    /// <summary>Controller Menu (Start) button: pause.</summary>
    public static bool PausePressed => Pad != null && Pad.startButton.wasPressedThisFrame;
    /// <summary>Controller A: confirm on cards like the crime-stopped screen.</summary>
    public static bool ConfirmPressed => Pad != null && Pad.buttonSouth.wasPressedThisFrame;

    private static bool AnyPadButton(Gamepad p) =>
        p.buttonSouth.isPressed || p.buttonWest.isPressed || p.buttonNorth.isPressed || p.buttonEast.isPressed
        || p.leftTrigger.isPressed || p.rightTrigger.isPressed || p.leftShoulder.isPressed || p.rightShoulder.isPressed
        || p.startButton.isPressed || p.selectButton.isPressed || p.dpad.ReadValue().sqrMagnitude > 0.5f;
}
