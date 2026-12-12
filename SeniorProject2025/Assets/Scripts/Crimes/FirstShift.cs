using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// A new player's first shift: a briefing card on the right that walks through the basics one step
/// at a time (move, your gear, get to a crime, stop it, drive, a street fight, a car chase, district
/// Heat, upgrading the station, hiring officers) and ticks each one off as you actually do it. Each new step is also called out
/// in big letters in the middle of the screen with a radio chime, and the card pulses until you've
/// had time to read it, so it isn't missed. Shown once per career; old saves skip it.
/// </summary>
public class FirstShift : MonoBehaviour
{
    private const string StepKey = "FirstShiftStep";
    private const int Done = 99;

    private enum Step { Move, Gear, GoToCrime, StopCrime, Drive, Backup, Chase, Heat, Station, Officers, Finished }

    private GameObject scripted;   // the street fight or getaway car this step sent you to
    private bool scriptedSent;

    private const float CardW = 540f, CardH = 250f;
    private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
    private static readonly Color Green = new Color(0.4f, 0.95f, 0.5f);

    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform card;
    private TextMeshProUGUI title, body, tip, counter;
    private Image stripe, outline;
    private Step step;
    private float stepAge, doneFlash, slideIn;
    private Vector3 startPos;
    private bool hasStart;
    private int startXP = -1;
    private bool stoppedAlready;
    private int startStation = -1; // the station level when the upgrade step started

    // The call-out in the middle of the screen when a step starts
    private CanvasGroup calloutGroup;
    private RectTransform callout;
    private TextMeshProUGUI calloutTitle, calloutKicker;
    private float calloutAge = 99f;
    private const float CalloutSeconds = 3.2f;

    // Gear step: tried both weapons?
    private bool sawGun, sawBaton;

    // Finishing a step: green and a chime for a moment before the next
    private bool doneLatched, completing;
    private float completeAge;
    private const float CompleteHold = 1.3f;

    // How long a card stays up at least, so it can be read (about 16 characters a second)
    private float ReadSeconds()
    {
        int chars = title.text.Length + body.text.Length + tip.text.Length;
        return Mathf.Clamp(chars / 16f, 5f, 14f);
    }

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

        // The card: bigger than before, with a gold outline that pulses while a step is new
        outline = RuntimeUI.Panel("Outline", canvas.transform, new Vector2(1f, 0.5f), new Vector2(-24f, 110f), new Vector2(CardW + 8f, CardH + 8f), Gold);
        outline.rectTransform.pivot = new Vector2(1f, 0.5f);
        outline.raycastTarget = false;
        Image bg = RuntimeUI.Panel("Card", outline.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardW, CardH), RuntimeUI.PanelColor);
        bg.raycastTarget = false;
        card = outline.rectTransform;
        RectTransform inner = bg.rectTransform;
        stripe = RuntimeUI.Panel("Stripe", inner, new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(8f, CardH), Gold);
        stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
        RuntimeUI.Text("Header", inner, "FIRST SHIFT  -  BRIEFING", 18, new Vector2(0f, 1f), new Vector2(150f, -22f), new Vector2(260f, 26f), TextAlignmentOptions.Left)
            .color = Gold;
        counter = RuntimeUI.Text("Counter", inner, "", 18, new Vector2(1f, 1f), new Vector2(-64f, -22f), new Vector2(100f, 26f), TextAlignmentOptions.Right);
        counter.color = new Color(1f, 1f, 1f, 0.55f);
        title = RuntimeUI.Text("Title", inner, "", 28, new Vector2(0f, 1f), new Vector2(CardW * 0.5f + 6f, -60f), new Vector2(CardW - 52f, 36f), TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        body = RuntimeUI.Text("Body", inner, "", 20, new Vector2(0f, 1f), new Vector2(CardW * 0.5f + 6f, -128f), new Vector2(CardW - 52f, 96f), TextAlignmentOptions.TopLeft);
        body.color = new Color(1f, 1f, 1f, 0.88f);
        tip = RuntimeUI.Text("Tip", inner, "", 17, new Vector2(0f, 0f), new Vector2(CardW * 0.5f + 6f, 34f), new Vector2(CardW - 52f, 52f), TextAlignmentOptions.BottomLeft);
        tip.color = new Color(Gold.r, Gold.g, Gold.b, 0.85f);
        // Longer steps shrink to fit rather than spill out of the card
        body.enableAutoSizing = true; body.fontSizeMin = 15f; body.fontSizeMax = 20f;
        tip.enableAutoSizing = true; tip.fontSizeMin = 13f; tip.fontSizeMax = 17f;

        // The call-out: big step name across the upper middle of the screen
        callout = RuntimeUI.Rect("Callout", canvas.transform, new Vector2(0.5f, 0.68f), Vector2.zero, new Vector2(900f, 120f));
        calloutGroup = callout.gameObject.AddComponent<CanvasGroup>();
        calloutGroup.alpha = 0f;
        calloutGroup.blocksRaycasts = false;
        Image band = RuntimeUI.Panel("Band", callout, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 120f), new Color(0f, 0f, 0f, 0.55f));
        band.raycastTarget = false;
        calloutKicker = RuntimeUI.Text("Kicker", callout, "NEW ORDERS", 22, new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(860f, 30f));
        calloutKicker.color = Gold;
        calloutKicker.characterSpacing = 10f;
        calloutTitle = RuntimeUI.Text("Title", callout, "", 46, new Vector2(0.5f, 0.5f), new Vector2(0f, -14f), new Vector2(860f, 60f));
        calloutTitle.fontStyle = FontStyles.Bold;
        calloutTitle.outlineWidth = 0.2f;
        calloutTitle.outlineColor = new Color32(0, 0, 0, 200);

        slideIn = 1f;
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
                body.text = "Walk around a little: " + K(GameAction.Forward) + K(GameAction.Left) + K(GameAction.Back) + K(GameAction.Right)
                            + " to move, " + K(GameAction.Sprint) + " to sprint, " + K(GameAction.Jump) + " to jump.";
                tip.text = "Your job: answer crimes around the city. Every crime you stop pays credits and XP.";
                break;
            case Step.Gear:
                title.text = "Know your gear";
                body.text = K(GameAction.Gun) + " pistol (lethal), " + K(GameAction.Baton) + " baton (non-lethal). " + K(GameAction.Fire)
                            + " shoots or swings, hold " + K(GameAction.Aim) + " for your shield, " + K(GameAction.Reload) + " reloads, "
                            + K(GameAction.Use) + " stim heals. Try both weapons.";
                tip.text = "Match the force to the crime: Tier I no weapons, Tier II baton, Tier III pistol. The wrong force is a failed stop.";
                break;
            case Step.GoToCrime:
                title.text = "Answer the call";
                body.text = "A crime is on the board (top left), with its tier and how far away it is. Follow its marker on the compass at the top, or press "
                            + K(GameAction.Map) + " for the map.";
                tip.text = "The colour of the tier badge tells you what force to use.";
                break;
            case Step.StopCrime:
                title.text = "Deal with it";
                body.text = "Tier I crimes are done without weapons. Parked car: walk up and press " + K(GameAction.Interact)
                            + " to write the ticket. Suspect: catch them and press " + K(GameAction.Interact) + " to handcuff.";
                tip.text = "Hitting or shooting a Tier I suspect fails the stop and pays less.";
                break;
            case Step.Drive:
                title.text = "Take a patrol car";
                body.text = "Walk up to a car and press " + K(GameAction.Interact) + " to get in. " + K(GameAction.Sprint) + " boosts, "
                            + K(GameAction.Brake) + " is the handbrake, " + K(GameAction.Use) + " turns on the siren.";
                tip.text = "Calls come in all over the city: a car gets you there fast.";
                break;
            case Step.Backup:
                title.text = "Backup requested";
                body.text = "A street fight just broke out across town. Drive there, pull out your baton " + K(GameAction.Baton)
                            + " and knock them down. Hold " + K(GameAction.Aim) + " to block their punches.";
                tip.text = "Tier II: baton only. Shooting makes it a failed stop.";
                break;
            case Step.Chase:
                title.text = "Reckless driver!";
                body.text = "Someone's tearing through the streets. Get in your car, find them on the compass and ram them until BUSTED fills.";
                tip.text = "Stay close: if they get too far ahead they escape.";
                break;
            case Step.Heat:
                title.text = "Cool down the district";
                body.text = "Every district has Heat (0-100), shown on the map " + K(GameAction.Map) + " and when you drive in. Stopping crimes cools it. Crimes left sitting heat it up, and a district with no officer on patrol slowly creeps back up to 60.";
                tip.text = "Hannara under " + Districts.UnlockHeat.ToString("0") + " Heat + station level 2 opens DelDedria. Get a district to 0 for a big Cleaned Up bonus.";
                break;
            case Step.Station:
                title.text = "Upgrade your station";
                body.text = "Head back to the police station (on the compass) and talk to the upgrade officer. Buy the next level under PRECINCT: each station level costs credits, needs a player level, adds officer slots and opens the next district.";
                tip.text = "The skill tree there buys more damage and health, which the higher tiers need.";
                break;
            case Step.Officers:
                title.text = "Hire police officers";
                body.text = "At the same upgrade officer, open POLICE OFFICERS. A Tier I, II or III officer patrols the district you pick and clears crimes up to their tier on their own. You get half the pay, and their district stops creeping back up in Heat.";
                tip.text = "Officers cost a wage every in-game day while on duty. Can't pay and they go off duty. Each station level gives more officer slots.";
                break;
            default:
                title.text = "Briefing done. Good luck out there";
                body.text = "Clear crimes to cool Hannara's Heat below " + Districts.UnlockHeat.ToString("0") + ", upgrade your station and put officers on patrol to open the rest of the city.";
                tip.text = "Press " + K(GameAction.Progress) + " any time to see your career.";
                break;
        }
        ShowCallout(step < Step.Finished ? title.text : "Briefing complete", step < Step.Finished ? "NEW ORDERS  " + ((int)step + 1) + " / " + (int)Step.Finished : "FIRST SHIFT");
    }

    private void ShowCallout(string text, string kicker)
    {
        calloutTitle.text = text.ToUpperInvariant();
        calloutKicker.text = kicker;
        calloutAge = 0f;
        Juice.TutorialPop();
    }

    private void Advance()
    {
        step++;
        scriptedSent = false;
        scripted = null;
        GameSave.SetInt(StepKey, step >= Step.Finished ? Done : (int)step);
        GameSave.Save();
        doneFlash = 0f; // the green was on the finished card; the new one starts gold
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
            case Step.Gear:
                // Done once you've held both weapons (or after a while, so nobody gets stuck here)
                FPShooting shooting = LocalPlayer.Shooting;
                if (shooting != null)
                {
                    if (shooting.currentWeapon == FPShooting.WeaponType.Gun) sawGun = true;
                    if (shooting.currentWeapon == FPShooting.WeaponType.Melee) sawBaton = true;
                }
                return sawGun && sawBaton && stepAge > 4f || stepAge > 30f || LocalPlayer.IsInCar;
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
            case Step.Heat:
                // Done once you've looked at the map (the Heat is on it), or after a good read
                return (LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen && stepAge > 2f) || stepAge > 40f;
            case Step.Station:
                // Done when an upgrade is actually bought, not when the precinct screen is opened
                if (startStation < 0) startStation = Station.Level;
                return Station.Level > startStation || Station.Level >= Station.MaxLevel;
            case Step.Officers:
                return OfficersScreen.ShowingOfficers;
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
        bool busy = PauseMenu.IsPausedNow || CrimeStoppedCard.AnyOpen || ProgressScreen.IsOpen || OfficersScreen.IsOpen
                    || StationScreen.IsOpen || SettingsScreen.BlocksEscape || OnlineOverlay.IsOpen
                    || (LocalPlayer.Map != null && LocalPlayer.Map.isMapOpen);
        if (!busy)
            stepAge += Time.deltaTime; // time behind the map or a menu doesn't count as reading
        group.alpha = Mathf.MoveTowards(group.alpha, busy || LocalPlayer.Transform == null ? 0f : 1f, Time.unscaledDeltaTime * 5f);

        // Slides in from the right the first time
        slideIn = Mathf.MoveTowards(slideIn, 0f, Time.unscaledDeltaTime * 2.5f);
        float ease = slideIn * slideIn;
        card.anchoredPosition = new Vector2(-24f + ease * (CardW + 60f), 110f);

        // A short green flash when a step ticks off, then the new step pulses gold for a few seconds
        doneFlash = completing ? 1f : Mathf.MoveTowards(doneFlash, 0f, Time.unscaledDeltaTime * 4f);
        float pulse = stepAge < 5f ? 0.5f + 0.5f * Mathf.Sin(stepAge * 8f) : 0f;
        card.localScale = Vector3.one * (1f + 0.06f * doneFlash + 0.02f * pulse);
        stripe.color = Color.Lerp(Gold, Green, doneFlash);
        Color edge = Color.Lerp(Gold, Green, doneFlash);
        edge.a = Mathf.Max(0.25f, Mathf.Max(doneFlash, pulse));
        outline.color = edge;

        // The call-out: in, hold, out (it waits while a menu or results card is up)
        if (!busy)
            calloutAge += Time.unscaledDeltaTime;
        float inK = Mathf.Clamp01(calloutAge / 0.25f), outK = Mathf.Clamp01((CalloutSeconds - calloutAge) / 0.5f);
        calloutGroup.alpha = busy ? 0f : Mathf.Min(inK, outK);
        callout.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, inK);

        // Done: the card turns green with a chime and holds a moment, then the next one pops up in gold
        if (completing)
        {
            if (busy) return;
            completeAge += Time.unscaledDeltaTime;
            if (completeAge < CompleteHold) return;
            completing = false;
            doneLatched = false;
            doneFlash = 0f;
        }
        else
        {
            // Remember the moment a step is done, but give the card time to be read first
            if (stepAge > 0.6f && !doneLatched && Complete())
                doneLatched = true;
            if (!doneLatched || stepAge < ReadSeconds() || busy)
                return;
            if (step < Step.Finished)
            {
                completing = true;
                completeAge = 0f;
                counter.text = "DONE";
                Juice.TutorialDone();
                return;
            }
        }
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
