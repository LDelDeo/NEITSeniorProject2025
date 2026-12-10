using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// A new player's first shift: a small briefing card on the right that walks through the basics one
/// step at a time (move, get to a crime, stop it, drive, a street fight, a car chase, spend the pay
/// at the station) and ticks
/// each one off as you actually do it. Shown once per career; old saves skip it.
/// </summary>
public class FirstShift : MonoBehaviour
{
    private const string StepKey = "FirstShiftStep";
    private const int Done = 99;

    private enum Step { Move, GoToCrime, StopCrime, Drive, Backup, Chase, Station, Finished }

    private GameObject scripted;   // the street fight or getaway car this step sent you to
    private bool scriptedSent;

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform card;
    private TextMeshProUGUI title, body, counter;
    private Image stripe;
    private Step step;
    private float stepAge, doneFlash;
    private Vector3 startPos;
    private bool hasStart;
    private int startXP = -1;
    private bool stoppedAlready;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => OnScene(scene);
        OnScene(SceneManager.GetActiveScene());
    }

    private static void OnScene(Scene scene)
    {
        if (scene.name != MultiplayerSession.GameScene || FindFirstObjectByType<FirstShift>() != null)
            return;
        // Old saves (already played) skip it
        if (!GameSave.HasKey(StepKey) && (GameSave.GetInt("Level", 1) > 1 || GameSave.GetInt("XP", 0) > 0))
            GameSave.SetInt(StepKey, Done);
        if (GameSave.GetInt(StepKey, 0) >= (int)Step.Finished)
            return;
        new GameObject("FirstShift").AddComponent<FirstShift>();
    }

    /// <summary>A new career sees it again.</summary>
    public static void ForgetSave() => GameSave.DeleteKey(StepKey);

    private void Start()
    {
        step = (Step)Mathf.Clamp(GameSave.GetInt(StepKey, 0), 0, (int)Step.Finished);
        canvas = RuntimeUI.CreateOverlayCanvas("FirstShiftCanvas", 15);
        canvas.transform.SetParent(transform, false);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        group.alpha = 0f;

        Image bg = RuntimeUI.Panel("Card", canvas.transform, new Vector2(1f, 0.5f), new Vector2(-28f, 120f), new Vector2(440f, 170f), RuntimeUI.PanelColor);
        card = bg.rectTransform;
        card.pivot = new Vector2(1f, 0.5f);
        stripe = RuntimeUI.Panel("Stripe", card, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 170f), new Color(1f, 0.84f, 0.3f));
        stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
        RuntimeUI.Text("Header", card, "FIRST SHIFT", 18, new Vector2(0f, 1f), new Vector2(120f, -22f), new Vector2(200f, 26f), TextAlignmentOptions.Left)
            .color = new Color(1f, 0.84f, 0.3f);
        counter = RuntimeUI.Text("Counter", card, "", 18, new Vector2(1f, 1f), new Vector2(-60f, -22f), new Vector2(100f, 26f), TextAlignmentOptions.Right);
        counter.color = new Color(1f, 1f, 1f, 0.5f);
        title = RuntimeUI.Text("Title", card, "", 26, new Vector2(0f, 1f), new Vector2(220f, -58f), new Vector2(400f, 34f), TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        body = RuntimeUI.Text("Body", card, "", 19, new Vector2(0f, 1f), new Vector2(220f, -112f), new Vector2(400f, 76f), TextAlignmentOptions.TopLeft);
        body.color = new Color(1f, 1f, 1f, 0.8f);
        Show();
    }

    private string K(GameAction a) => "[" + GameInput.Label(a) + "]";

    private void Show()
    {
        stepAge = 0f;
        counter.text = step < Step.Finished ? ((int)step + 1) + " / " + (int)Step.Finished : "";
        switch (step)
        {
            case Step.Move:
                title.text = "Welcome to the force, rookie";
                body.text = "Walk around a little. " + K(GameAction.Forward) + K(GameAction.Left) + K(GameAction.Back) + K(GameAction.Right)
                            + " to move, " + K(GameAction.Sprint) + " to sprint.";
                break;
            case Step.GoToCrime:
                title.text = "Answer the call";
                body.text = "A crime is on the board (top left). Follow the compass at the top of the screen, or press "
                            + K(GameAction.Map) + " for the map.";
                break;
            case Step.StopCrime:
                title.text = "Deal with it";
                body.text = "Tier I crimes are done without weapons: catch the suspect and press " + K(GameAction.Interact)
                            + " to handcuff, or write the parking ticket.";
                break;
            case Step.Drive:
                title.text = "Take a patrol car";
                body.text = "Walk up to a car and press " + K(GameAction.Interact) + " to get in. " + K(GameAction.Use) + " turns on the siren.";
                break;
            case Step.Backup:
                title.text = "Backup requested";
                body.text = "A street fight just broke out across town. Drive over, take out your baton " + K(GameAction.Baton)
                            + " and knock them down. Shooting makes it a failed stop.";
                break;
            case Step.Chase:
                title.text = "Reckless driver!";
                body.text = "Someone's tearing through the streets. Get in your car, find them on the compass and ram them until BUSTED fills.";
                break;
            case Step.Station:
                title.text = "Spend your pay";
                body.text = "Visit the upgrade officer at the police station: skill tree, PRECINCT (station and districts) and officers.";
                break;
            default:
                title.text = "Briefing done. Good luck out there";
                body.text = "Cool Hannara's Heat below 40 and upgrade your station to open DelDedria.";
                break;
        }
    }

    private void Advance()
    {
        step++;
        scriptedSent = false;
        scripted = null;
        GameSave.SetInt(StepKey, step >= Step.Finished ? Done : (int)step);
        GameSave.Save();
        doneFlash = 1f;
        Show();
    }

    private bool Complete()
    {
        Transform me = LocalPlayer.IsInCar && LocalPlayer.Car.car != null ? LocalPlayer.Car.car.transform : LocalPlayer.Transform;
        PlayerData data = LocalPlayer.Data;
        switch (step)
        {
            case Step.Move:
                if (me == null) return false;
                if (!hasStart) { startPos = me.position; hasStart = true; }
                return (me.position - startPos).sqrMagnitude > 12f * 12f;
            case Step.GoToCrime:
                if (me == null) return false;
                if (data != null && startXP < 0) startXP = data.xp;
                foreach (var (crime, _, _) in CrimesHud.Found)
                    if (crime != null && (crime.transform.position - me.position).sqrMagnitude < 20f * 20f)
                        return true;
                if (data != null && data.xp != startXP)
                    return stoppedAlready = true; // already dealt with one on the way
                return false;
            case Step.StopCrime:
                if (stoppedAlready) return true;
                if (data == null) return false;
                if (startXP < 0) startXP = data.xp;
                return data.xp != startXP || data.level > 1;
            case Step.Drive:
                return LocalPlayer.IsInCar;
            case Step.Backup:
            case Step.Chase:
                return ScriptedCallDone(me);
            case Step.Station:
                return OfficersScreen.IsOpen || StationScreen.IsOpen || SceneManager.GetActiveScene().name.Contains("Upgrade");
            default:
                return stepAge > 9f;
        }
    }

    // The street fight / reckless driver: sent when the step starts, done when it's over. If it
    // can't run (online teammate, nowhere to put it) or drags on, the briefing moves on without it.
    private bool ScriptedCallDone(Transform me)
    {
        if (!scriptedSent)
        {
            scriptedSent = true;
            CrimeSpawner spawner = CrimeSpawner.Instance;
            scripted = spawner != null && me != null
                ? spawner.SpawnFirstShiftCrime(step == Step.Backup ? "StreetFight" : PursuitCrime.Key, me.position)
                : null;
            return scripted == null;
        }
        if (scripted == null || stepAge > 360f)
            return true;
        PursuitCrime chase = scripted.GetComponent<PursuitCrime>();
        return chase != null && (chase.Current == PursuitCrime.State.Busted || chase.Current == PursuitCrime.State.Escaped);
    }

    private void Update()
    {
        if (canvas == null) return;
        stepAge += Time.deltaTime;

        bool busy = PauseMenu.IsPausedNow || CrimeStoppedCard.AnyOpen || ProgressScreen.IsOpen || OfficersScreen.IsOpen
                    || StationScreen.IsOpen || SettingsScreen.BlocksEscape || OnlineOverlay.IsOpen
                    || (LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen && step != Step.GoToCrime);
        group.alpha = Mathf.MoveTowards(group.alpha, busy || LocalPlayer.Transform == null ? 0f : 1f, Time.unscaledDeltaTime * 5f);

        // A short gold flash when a step ticks off
        doneFlash = Mathf.MoveTowards(doneFlash, 0f, Time.unscaledDeltaTime * 2f);
        card.localScale = Vector3.one * (1f + 0.05f * doneFlash);
        stripe.color = Color.Lerp(new Color(1f, 0.84f, 0.3f), new Color(0.4f, 0.95f, 0.5f), doneFlash);

        if (stepAge < 0.6f) return; // let the new step be read first
        if (Complete())
        {
            if (step >= Step.Finished)
            {
                Destroy(gameObject);
                return;
            }
            if (step == Step.StopCrime) startXP = -1;
            Advance();
        }
    }
}
