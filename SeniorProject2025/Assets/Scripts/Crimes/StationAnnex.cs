using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// The police station's annex: a second building on the empty lot west of the station, joined to it
/// by a covered walkway. Its four rooms open one by one as the station levels up (2-5):
///   Briefing Room (2)  - district board, opens the Station screen
///   Armory (3)         - med locker, patches you up to full health
///   Holding Cells (4)  - the cells behind the level 4 "+20% pay" perk
///   Command Center (5) - dispatch console, opens the Officers screen
/// Locked rooms keep a closed door with a sign saying which station level opens them.
///
/// Built from code when MainScene loads (nothing is saved in the scene), so it follows the station
/// level on every machine, online too (Station.Level is the host's station there).
/// </summary>
public class StationAnnex : MonoBehaviour
{
    // World placement: the flat lot west of the station (station is around x -133..-108, z 10..46)
    private static readonly Vector3 Origin = new Vector3(-159f, -0.62f, 21f);
    private const float HalfX = 17f, HalfZ = 14f, WallHeight = 4.5f, Wall = 0.3f;
    private const float CorridorHalf = 2.5f, DoorWidth = 2.4f, DoorHeight = 3f;
    private const float InteractRange = 2.4f;

    private class Room
    {
        public string name;
        public int level;
        public GameObject door;
        public Light light;
        public TextMeshPro sign;
    }

    private class Spot
    {
        public Vector3 position;
        public string prompt;
        public int level;
        public System.Action use;
    }

    private readonly List<Room> rooms = new List<Room>();
    private readonly List<Spot> spots = new List<Spot>();
    private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    private Material template;
    private int shownLevel = -1;
    private float nextCheck;
    private float healReadyAt;
    private TextMeshProUGUI prompt;

    private static readonly Color WallCol = new Color(0.82f, 0.82f, 0.78f);
    private static readonly Color OuterCol = new Color(0.30f, 0.36f, 0.48f);
    private static readonly Color FloorCol = new Color(0.36f, 0.37f, 0.40f);
    private static readonly Color RoofCol = new Color(0.22f, 0.23f, 0.26f);
    private static readonly Color TrimCol = new Color(0.10f, 0.20f, 0.45f);
    private static readonly Color DoorCol = new Color(0.16f, 0.22f, 0.34f);
    private static readonly Color WoodCol = new Color(0.45f, 0.32f, 0.20f);
    private static readonly Color MetalCol = new Color(0.25f, 0.27f, 0.30f);
    private static readonly Color DarkCol = new Color(0.08f, 0.08f, 0.10f);
    private static readonly Color ScreenCol = new Color(0.25f, 0.65f, 1f);
    private static readonly Color BoardCol = new Color(0.95f, 0.95f, 0.95f);
    private static readonly Color GreenCol = new Color(0.25f, 0.40f, 0.25f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (FindFirstObjectByType<StationAnnex>() != null)
            return;
        GameObject station = GameObject.Find("NewCity/Interactables/PoliceStation");
        if (station == null)
            return;
        var go = new GameObject("PoliceStationAnnex");
        go.transform.position = Origin;
        go.AddComponent<StationAnnex>().Build(station);
    }

    // ---------------------------------------------------------------- building

    private void Build(GameObject station)
    {
        Renderer r = station.GetComponentInChildren<Renderer>();
        template = r != null ? r.sharedMaterial : null;

        Transform shell = new GameObject("Shell").transform;
        shell.SetParent(transform, false);

        // Floor, roof, trim
        Box(shell, "Floor", new Vector3(0f, 0.05f, 0f), new Vector3(HalfX * 2f, 0.1f, HalfZ * 2f), FloorCol);
        Box(shell, "Roof", new Vector3(0f, WallHeight + 0.15f, 0f), new Vector3(HalfX * 2f + 0.6f, 0.3f, HalfZ * 2f + 0.6f), RoofCol);
        Box(shell, "Ceiling", new Vector3(0f, WallHeight - 0.02f, 0f), new Vector3(HalfX * 2f, 0.04f, HalfZ * 2f), WallCol, false);
        Box(shell, "TrimN", new Vector3(0f, WallHeight - 0.5f, HalfZ + 0.2f), new Vector3(HalfX * 2f + 0.4f, 0.4f, 0.1f), TrimCol, false);
        Box(shell, "TrimS", new Vector3(0f, WallHeight - 0.5f, -HalfZ - 0.2f), new Vector3(HalfX * 2f + 0.4f, 0.4f, 0.1f), TrimCol, false);
        Box(shell, "TrimW", new Vector3(-HalfX - 0.2f, WallHeight - 0.5f, 0f), new Vector3(0.1f, 0.4f, HalfZ * 2f + 0.4f), TrimCol, false);
        Box(shell, "TrimE", new Vector3(HalfX + 0.2f, WallHeight - 0.5f, 0f), new Vector3(0.1f, 0.4f, HalfZ * 2f + 0.4f), TrimCol, false);

        // Outer walls (east wall has the front door, facing the station)
        WallX(shell, "WallN", HalfZ, -HalfX, HalfX, null, OuterCol);
        WallX(shell, "WallS", -HalfZ, -HalfX, HalfX, null, OuterCol);
        WallZ(shell, "WallW", -HalfX, -HalfZ, HalfZ, null, OuterCol);
        WallZ(shell, "WallE", HalfX, -HalfZ, HalfZ, new[] { 0f }, OuterCol, 3f);

        // Corridor walls with a doorway into each room, and the walls between rooms
        float[] doors = { -HalfX / 2f, HalfX / 2f };
        WallX(shell, "CorridorN", CorridorHalf, -HalfX, HalfX, doors, WallCol);
        WallX(shell, "CorridorS", -CorridorHalf, -HalfX, HalfX, doors, WallCol);
        WallZ(shell, "DividerN", 0f, CorridorHalf, HalfZ, null, WallCol);
        WallZ(shell, "DividerS", 0f, -HalfZ, -CorridorHalf, null, WallCol);

        // Outside: sign over the door, steps, walkway with a canopy over to the station's lot
        Sign(shell, "PRECINCT ANNEX", new Vector3(HalfX + 0.25f, 3.75f, 0f), Vector3.left, new Vector2(7f, 0.9f), Color.white);
        Box(shell, "Walkway", new Vector3(HalfX + 5.5f, 0.03f, 0f), new Vector3(11f, 0.06f, 3.6f), FloorCol, false);
        Box(shell, "Canopy", new Vector3(HalfX + 5.5f, 3.3f, 0f), new Vector3(11f, 0.15f, 4f), TrimCol, true);
        for (int i = 0; i < 3; i++)
            for (int s = -1; s <= 1; s += 2)
                Box(shell, "CanopyPost", new Vector3(HalfX + 1.5f + i * 4.5f, 1.65f, s * 1.8f), new Vector3(0.15f, 3.3f, 0.15f), MetalCol);

        // Lobby at the east end of the corridor: front desk and a bench
        Box(shell, "FrontDesk", new Vector3(HalfX - 3f, 0.6f, 1.6f), new Vector3(2.6f, 1.1f, 0.7f), WoodCol);
        Box(shell, "Bench", new Vector3(HalfX - 3f, 0.3f, -2.1f), new Vector3(2.4f, 0.45f, 0.5f), MetalCol);
        Sign(shell, "ANNEX  |  Rooms open as the station grows", new Vector3(-HalfX + 0.2f, 3f, 0f), Vector3.left, new Vector2(4.6f, 0.6f), TrimCol);
        CeilingLight(shell, new Vector3(HalfX - 5f, 0f, 0f), 2.2f, 12f);
        CeilingLight(shell, new Vector3(-HalfX + 5f, 0f, 0f), 2.2f, 12f);

        BuildBriefing(new Vector3(HalfX / 2f, 0f, (HalfZ + CorridorHalf) / 2f));
        BuildArmory(new Vector3(HalfX / 2f, 0f, -(HalfZ + CorridorHalf) / 2f));
        BuildCells(new Vector3(-HalfX / 2f, 0f, (HalfZ + CorridorHalf) / 2f));
        BuildCommand(new Vector3(-HalfX / 2f, 0f, -(HalfZ + CorridorHalf) / 2f));

        // Pedestrians walk around the building instead of into its walls
        var obstacle = gameObject.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0f, WallHeight / 2f, 0f);
        obstacle.size = new Vector3(HalfX * 2f + 1f, WallHeight, HalfZ * 2f + 1f);
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;

        // Doors stay separate (they switch on and off), everything else batches together
        StaticBatchingUtility.Combine(shell.gameObject);

        BuildPrompt();
        Apply(true);
    }

    // c = room centre at floor level; north rooms have their back wall at +z, south rooms at -z
    private Room NewRoom(string name, int level, Vector3 c)
    {
        bool north = c.z > 0f;
        float doorZ = north ? CorridorHalf : -CorridorHalf;
        var room = new Room { name = name, level = level };

        room.door = Box(transform, name + " Door", new Vector3(c.x, DoorHeight / 2f, doorZ), new Vector3(DoorWidth, DoorHeight, 0.12f), DoorCol);
        Vector3 facing = north ? Vector3.forward : Vector3.back; // the way someone in the corridor looks at it
        room.sign = Sign(transform, "", new Vector3(c.x, DoorHeight + 0.55f, doorZ - facing.z * 0.2f), facing, new Vector2(3.6f, 0.8f), Color.white);

        var lightGo = new GameObject(name + " Light");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = c + new Vector3(0f, WallHeight - 0.6f, 0f);
        room.light = lightGo.AddComponent<Light>();
        room.light.type = LightType.Point;
        room.light.range = 13f;
        room.light.intensity = 2.5f;
        room.light.shadows = LightShadows.None;
        Box(transform.Find("Shell"), "Lamp", c + new Vector3(0f, WallHeight - 0.08f, 0f), new Vector3(1.6f, 0.08f, 0.5f), Color.white, false);

        rooms.Add(room);
        return room;
    }

    private void BuildBriefing(Vector3 c)
    {
        NewRoom("Briefing Room", 2, c);
        Transform s = transform.Find("Shell");
        float back = c.z + 5.4f;
        Box(s, "Whiteboard", new Vector3(c.x, 2f, back), new Vector3(5f, 1.8f, 0.08f), BoardCol, false);
        Box(s, "BoardFrame", new Vector3(c.x, 2f, back + 0.02f), new Vector3(5.2f, 2f, 0.06f), MetalCol, false);
        Box(s, "Podium", new Vector3(c.x - 3.5f, 0.6f, back - 1.6f), new Vector3(0.8f, 1.2f, 0.6f), WoodCol);
        Box(s, "MapPin", new Vector3(c.x - 1.2f, 2.3f, back - 0.06f), new Vector3(1.4f, 0.9f, 0.02f), new Color(0.9f, 0.4f, 0.3f), false);
        Box(s, "MapPin", new Vector3(c.x + 1.0f, 1.7f, back - 0.06f), new Vector3(1.6f, 0.7f, 0.02f), new Color(0.3f, 0.7f, 0.9f), false);
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = new Vector3(c.x - 3.3f + i * 2.2f, 0f, back - 4f - row * 1.7f);
                Box(s, "Seat", p + new Vector3(0f, 0.45f, 0f), new Vector3(0.55f, 0.08f, 0.55f), TrimCol);
                Box(s, "SeatBack", p + new Vector3(0f, 0.8f, -0.25f), new Vector3(0.55f, 0.65f, 0.06f), TrimCol);
                Box(s, "SeatLeg", p + new Vector3(0f, 0.22f, 0f), new Vector3(0.08f, 0.44f, 0.08f), MetalCol);
            }
        spots.Add(new Spot
        {
            position = transform.TransformPoint(new Vector3(c.x, 0f, back - 1.2f)),
            prompt = "[E] District board", level = 2,
            use = () => { if (!StationScreen.IsOpen) StationScreen.Open(); }
        });
    }

    private void BuildArmory(Vector3 c)
    {
        NewRoom("Armory", 3, c);
        Transform s = transform.Find("Shell");
        float back = c.z - 5.4f;
        for (int i = 0; i < 3; i++)
        {
            float x = c.x - 5f + i * 3.2f;
            Box(s, "Rack", new Vector3(x, 1.4f, back + 0.15f), new Vector3(2.6f, 2.4f, 0.12f), MetalCol);
            for (int g = 0; g < 5; g++)
                Box(s, "Rifle", new Vector3(x - 1f + g * 0.5f, 1.5f, back + 0.3f), new Vector3(0.08f, 1.3f, 0.12f), DarkCol, false);
        }
        for (int i = 0; i < 5; i++)
            Box(s, "Locker", new Vector3(c.x + 8.1f, 1f, c.z - 3f + i * 0.9f), new Vector3(0.5f, 2f, 0.85f), new Color(0.30f, 0.36f, 0.30f));
        Box(s, "Workbench", new Vector3(c.x, 0.5f, c.z), new Vector3(3.2f, 1f, 1.2f), WoodCol);
        Box(s, "AmmoCrate", new Vector3(c.x - 5.5f, 0.35f, c.z + 1.2f), new Vector3(1.2f, 0.7f, 0.8f), GreenCol);
        Box(s, "AmmoCrate", new Vector3(c.x - 5.3f, 1.0f, c.z + 1.2f), new Vector3(1.0f, 0.6f, 0.7f), GreenCol);
        Box(s, "AmmoCrate", new Vector3(c.x - 4f, 0.35f, c.z + 1.4f), new Vector3(1.2f, 0.7f, 0.8f), GreenCol);
        // Med locker: white with a red cross
        Vector3 med = new Vector3(c.x + 5.2f, 0f, back + 0.3f);
        Box(s, "MedLocker", med + new Vector3(0f, 1f, 0f), new Vector3(1.4f, 2f, 0.5f), BoardCol);
        Box(s, "Cross", med + new Vector3(0f, 1.4f, 0.26f), new Vector3(0.6f, 0.18f, 0.02f), new Color(0.85f, 0.15f, 0.15f), false);
        Box(s, "Cross", med + new Vector3(0f, 1.4f, 0.26f), new Vector3(0.18f, 0.6f, 0.02f), new Color(0.85f, 0.15f, 0.15f), false);
        spots.Add(new Spot
        {
            position = transform.TransformPoint(med + new Vector3(0f, 0f, 1f)),
            prompt = "[E] Med locker: patch up", level = 3,
            use = Heal
        });
    }

    private void BuildCells(Vector3 c)
    {
        NewRoom("Holding Cells", 4, c);
        Transform s = transform.Find("Shell");
        float back = c.z + 5.6f;
        float front = c.z + 1.2f; // bars line
        for (int cell = 0; cell < 3; cell++)
        {
            float x0 = c.x - 8.2f + cell * 5.47f, x1 = x0 + 5.47f;
            if (cell > 0)
                Box(s, "CellWall", new Vector3(x0, WallHeight / 2f, (front + back) / 2f), new Vector3(0.2f, WallHeight, back - front), WallCol);
            for (float x = x0 + 0.3f; x < x1 - 0.1f; x += 0.3f)
                Box(s, "Bar", new Vector3(x, 1.5f, front), new Vector3(0.05f, 3f, 0.05f), MetalCol, false);
            Box(s, "BarRail", new Vector3((x0 + x1) / 2f, 3f, front), new Vector3(x1 - x0, 0.1f, 0.1f), MetalCol, false);
            // Invisible wall on the bar line so nobody walks through the bars
            GameObject block = Box(s, "BarBlock", new Vector3((x0 + x1) / 2f, 1.5f, front), new Vector3(x1 - x0, 3f, 0.1f), MetalCol);
            block.GetComponent<Renderer>().enabled = false;
            Box(s, "CellBench", new Vector3((x0 + x1) / 2f, 0.3f, back - 0.4f), new Vector3(3f, 0.45f, 0.6f), MetalCol);
        }
        Box(s, "BookingDesk", new Vector3(c.x + 5.5f, 0.55f, c.z - 2.5f), new Vector3(2.2f, 1.1f, 0.8f), WoodCol);
        Sign(s, "HOLDING  |  +20% PAY", new Vector3(c.x, 3.6f, front - 0.08f), Vector3.forward, new Vector2(5f, 0.6f), Color.white);
    }

    private void BuildCommand(Vector3 c)
    {
        NewRoom("Command Center", 5, c);
        Transform s = transform.Find("Shell");
        float back = c.z - 5.6f;
        Box(s, "ScreenWall", new Vector3(c.x, 2.3f, back + 0.1f), new Vector3(10f, 2.6f, 0.1f), DarkCol, false);
        for (int i = 0; i < 3; i++)
            Box(s, "Screen", new Vector3(c.x - 3.3f + i * 3.3f, 2.3f, back + 0.17f), new Vector3(3f, 2.2f, 0.02f), ScreenCol, false);
        for (int i = 0; i < 4; i++)
        {
            Vector3 d = new Vector3(c.x - 4.5f + i * 3f, 0f, c.z - 1.5f);
            Box(s, "Desk", d + new Vector3(0f, 0.4f, 0f), new Vector3(2.2f, 0.8f, 0.9f), MetalCol);
            Box(s, "Monitor", d + new Vector3(0f, 1.1f, -0.15f), new Vector3(0.9f, 0.55f, 0.06f), ScreenCol, false);
            Box(s, "Chair", d + new Vector3(0f, 0.45f, 0.9f), new Vector3(0.55f, 0.1f, 0.55f), DarkCol);
        }
        Box(s, "MapTable", new Vector3(c.x, 0.5f, c.z + 2.4f), new Vector3(4f, 1f, 1.8f), DarkCol);
        Box(s, "MapTop", new Vector3(c.x, 1.01f, c.z + 2.4f), new Vector3(3.8f, 0.02f, 1.6f), GreenCol, false);
        Vector3 console = new Vector3(c.x + 6.2f, 0f, c.z + 2.4f);
        Box(s, "Console", console + new Vector3(0f, 0.55f, 0f), new Vector3(1f, 1.1f, 1.6f), MetalCol);
        Box(s, "ConsoleScreen", console + new Vector3(-0.3f, 1.3f, 0f), new Vector3(0.06f, 0.6f, 1.2f), ScreenCol, false);
        spots.Add(new Spot
        {
            position = transform.TransformPoint(console + new Vector3(-1.2f, 0f, 0f)),
            prompt = "[E] Dispatch: manage officers", level = 5,
            use = () => { if (!OfficersScreen.IsOpen) OfficersScreen.Open(); }
        });
    }

    // ---------------------------------------------------------------- level

    private void Apply(bool first)
    {
        int level = Station.Level;
        if (level == shownLevel)
            return;
        foreach (Room room in rooms)
        {
            bool open = level >= room.level;
            room.door.SetActive(!open);
            room.light.enabled = open;
            room.sign.text = open
                ? room.name.ToUpper()
                : room.name.ToUpper() + "\n<size=60%>LOCKED  |  Station level " + room.level + " (" + Station.Names[room.level] + ")</size>";
            room.sign.color = open ? Color.white : new Color(1f, 0.75f, 0.4f);
            if (!first && open && room.level == level && level == shownLevel + 1)
                MultiplayerToast.Show("New room in the station annex: " + room.name);
        }
        shownLevel = level;
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.5f;
            Apply(false);
        }

        Spot near = null;
        Transform me = LocalPlayer.Transform;
        bool busy = StationScreen.IsOpen || OfficersScreen.IsOpen || PauseMenu.IsPausedNow || LocalPlayer.IsInCar;
        if (me != null && !busy)
            foreach (Spot spot in spots)
            {
                if (Station.Level < spot.level) continue;
                Vector3 d = me.position - spot.position;
                d.y = 0f;
                if (d.sqrMagnitude < InteractRange * InteractRange && Mathf.Abs(me.position.y - spot.position.y) < 3f)
                { near = spot; break; }
            }

        if (prompt != null)
        {
            prompt.gameObject.SetActive(near != null);
            if (near != null) prompt.text = near.prompt;
        }
        if (near != null && GameInput.Down(GameAction.Interact) && !ChatBox.BlocksKeys)
            near.use();
    }

    private void Heal()
    {
        PlayerStats stats = LocalPlayer.Stats;
        if (stats == null) return;
        if (Time.time < healReadyAt)
        {
            MultiplayerToast.Show("Med locker restocks in " + Mathf.CeilToInt(healReadyAt - Time.time) + "s");
            return;
        }
        if (stats.health >= stats.maxHealth)
        {
            MultiplayerToast.Show("You're already at full health");
            return;
        }
        stats.health = stats.maxHealth;
        healReadyAt = Time.time + 90f;
        PlayerHealth health = LocalPlayer.Health;
        if (health != null && health.HealthText != null)
            health.HealthText.text = "HP: " + Mathf.CeilToInt(stats.health);
        MultiplayerToast.Show("Patched up to full health");
    }

    private void BuildPrompt()
    {
        Canvas canvas = RuntimeUI.CreateOverlayCanvas("AnnexPrompt", 40);
        canvas.transform.SetParent(transform, false);
        prompt = RuntimeUI.Text("Prompt", canvas.transform, "", 30, new Vector2(0.5f, 0f), new Vector2(0f, 220f), new Vector2(900f, 50f));
        prompt.fontStyle = FontStyles.Bold;
        prompt.gameObject.SetActive(false);
    }

    // ---------------------------------------------------------------- helpers

    private GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Color color, bool collider = true)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        if (!collider) Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = Mat(color);
        r.shadowCastingMode = size.y < 0.2f || size.x < 0.2f || size.z < 0.2f
            ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
        return go;
    }

    // A wall along x at depth z, from x0 to x1, with doorways centred at gaps
    private void WallX(Transform parent, string name, float z, float x0, float x1, float[] gaps, Color col, float gapWidth = DoorWidth)
    {
        float start = x0;
        if (gaps != null)
            foreach (float g in gaps)
            {
                float a = g - gapWidth / 2f, b = g + gapWidth / 2f;
                if (a > start) Box(parent, name, new Vector3((start + a) / 2f, WallHeight / 2f, z), new Vector3(a - start, WallHeight, Wall), col);
                Box(parent, name + "Lintel", new Vector3(g, (DoorHeight + WallHeight) / 2f, z), new Vector3(gapWidth, WallHeight - DoorHeight, Wall), col);
                start = b;
            }
        if (x1 > start) Box(parent, name, new Vector3((start + x1) / 2f, WallHeight / 2f, z), new Vector3(x1 - start, WallHeight, Wall), col);
    }

    private void WallZ(Transform parent, string name, float x, float z0, float z1, float[] gaps, Color col, float gapWidth = DoorWidth)
    {
        float start = z0;
        if (gaps != null)
            foreach (float g in gaps)
            {
                float a = g - gapWidth / 2f, b = g + gapWidth / 2f;
                if (a > start) Box(parent, name, new Vector3(x, WallHeight / 2f, (start + a) / 2f), new Vector3(Wall, WallHeight, a - start), col);
                Box(parent, name + "Lintel", new Vector3(x, (DoorHeight + WallHeight) / 2f, g), new Vector3(Wall, WallHeight - DoorHeight, gapWidth), col);
                start = b;
            }
        if (z1 > start) Box(parent, name, new Vector3(x, WallHeight / 2f, (start + z1) / 2f), new Vector3(Wall, WallHeight, z1 - start), col);
    }

    // World text; lookDir is the direction a reader looks while reading it
    private TextMeshPro Sign(Transform parent, string text, Vector3 localPos, Vector3 lookDir, Vector2 size, Color color)
    {
        var go = new GameObject("Sign");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.LookRotation(lookDir);
        TextMeshPro t = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = MultiplayerUIStyle.Current != null ? MultiplayerUIStyle.Current.mainFont : null;
        if (font != null) t.font = font;
        t.rectTransform.sizeDelta = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.5f;
        t.fontSizeMax = 8f;
        t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = FontStyles.Bold;
        t.color = color;
        t.text = text;
        return t;
    }

    private void CeilingLight(Transform parent, Vector3 localPos, float intensity, float range)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos + new Vector3(0f, WallHeight - 0.6f, 0f);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        Box(parent, "Lamp", localPos + new Vector3(0f, WallHeight - 0.08f, 0f), new Vector3(1.6f, 0.08f, 0.5f), Color.white, false);
    }

    private Material Mat(Color color)
    {
        if (materials.TryGetValue(color, out Material m))
            return m;
        if (template != null)
            m = new Material(template);
        else
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            m = lit != null ? new Material(lit) : new Material(Shader.Find("Standard"));
        }
        m.name = "Annex " + ColorUtility.ToHtmlStringRGB(color);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        materials[color] = m;
        return m;
    }

    private void OnDestroy()
    {
        foreach (Material m in materials.Values)
            if (m != null) Destroy(m);
    }
}
