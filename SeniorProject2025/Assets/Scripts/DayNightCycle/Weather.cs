using UnityEngine;

public class Weather : MonoBehaviour
{
    [Header("Weather Conditions")]
    public ParticleSystem[] currentWeather;
    public AudioSource weatherAmbiance;
    public string weatherConditions = "";

    [Header("Grabs")]
    public Transform player;
    public Vector3 offset = new Vector3(0, 10f, 0);
    public LightingManager lightingManager;

    /// <summary>0 = clear, 1 = fully overcast. The lighting fades towards it (greyer fog, dimmer sun, softer shadows).</summary>
    public static float OvercastTarget { get; private set; }

    [Header("Weather Cycle")]
    private float weatherChange = 150f; // 2.5 Minutes
    private float currentTimer = 0f;

    // Fireflies/moths are looked up again every few seconds instead of every frame
    private const float InsectRefreshInterval = 3f;
    private float insectRefreshTimer;
    private bool? insectsWereOut;

    // Weather States
    // [0] = Rain + Cloudy
    // [1] = Clear/Dusty
    // [2] = Cloudy
    private const int RainIndex = 0;
    private const int ClearIndex = 1;
    private const int CloudyIndex = 2;

    void Start()
    {
        PickRandomWeather();
    }

    void LateUpdate()
    {
        // Rain and dust follow the player around
        if (weatherConditions == "Raining" || weatherConditions == "Clear")
        {
            Vector3 followPosition = player.position + offset;

            foreach (ParticleSystem weatherSystem in currentWeather)
                weatherSystem.transform.position = followPosition;
        }
    }

    public void Update()
    {
        // Fire Flies & Moths at Night
        FliesAndMoths();

        // Random Weather Changes
        WeatherCycle();
    }

    private void FliesAndMoths()
    {
        // After sunset, before sunrise
        bool isNight = lightingManager.TimeOfDay > 0.75f || lightingManager.TimeOfDay < 0.25f;

        insectRefreshTimer -= Time.deltaTime;
        bool refresh = insectRefreshTimer <= 0f;
        if (!refresh && insectsWereOut == isNight)
            return;

        insectRefreshTimer = InsectRefreshInterval;
        insectsWereOut = isNight;

        SetParticles(GameObject.FindGameObjectsWithTag("FireFly"), isNight);
        SetParticles(GameObject.FindGameObjectsWithTag("Flies"), isNight);
    }

    private static void SetParticles(GameObject[] objects, bool play)
    {
        foreach (GameObject obj in objects)
        {
            if (!obj.TryGetComponent(out ParticleSystem ps))
                continue;

            if (play && !ps.isPlaying)
                ps.Play();
            else if (!play && ps.isPlaying)
                ps.Stop();
        }
    }

    private void WeatherCycle()
    {
        currentTimer += Time.deltaTime;

        if (currentTimer >= weatherChange)
        {
            currentTimer = 0f;
            PickRandomWeather();
        }
    }

    private void PickRandomWeather()
    {
        switch (Random.Range(0, currentWeather.Length))
        {
            case RainIndex: Rain(); break;
            case ClearIndex: Clear(); break;
            case CloudyIndex: Cloudy(); break;
        }
    }

    private void SetActiveWeather(int index)
    {
        for (int i = 0; i < currentWeather.Length; i++)
        {
            if (i == index)
                currentWeather[i].Play();
            else
                currentWeather[i].Stop();
        }
    }

    private void Rain()
    {
        SetActiveWeather(RainIndex);
        weatherAmbiance.Play();
        weatherConditions = "Raining";
        OvercastTarget = 1f;
    }

    private void Clear()
    {
        SetActiveWeather(ClearIndex);
        weatherAmbiance.Stop();
        weatherConditions = "Clear";
        OvercastTarget = 0f;
    }

    private void Cloudy()
    {
        SetActiveWeather(CloudyIndex);
        weatherAmbiance.Stop();
        weatherConditions = "Cloudy";
        OvercastTarget = 0.55f;
    }
}
