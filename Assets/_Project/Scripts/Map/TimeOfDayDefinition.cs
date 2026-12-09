using UnityEngine;

namespace TurnBasedTactics.Map
{
    /// <summary>
    /// Waktu pertempuran (siang / senja / malam berkabut): arah & warna cahaya, ambient, kabut Unity, dan jarak pandang
    /// fog of war. Jarak pandang adalah efek gameplay utama: malam = musuh baru terlihat dari dekat.
    /// </summary>
    [CreateAssetMenu(menuName = "Turn Based Tactics/Map/Time Of Day", fileName = "TOD_Day")]
    public class TimeOfDayDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "Siang";
        [SerializeField] private Vector3 sunEuler = new Vector3(50f, -30f, 0f);
        [SerializeField] private Color sunColor = new Color(1f, 0.96f, 0.88f);
        [SerializeField, Range(0f, 2f)] private float sunIntensity = 1.1f;
        [SerializeField, Range(0f, 1f)] private float shadowStrength = 0.7f;
        [SerializeField] private Color ambientColor = new Color(0.55f, 0.6f, 0.68f);
        [SerializeField] private Color backgroundColor = new Color(0.45f, 0.6f, 0.75f);

        [Header("Kabut Unity (visual)")]
        [SerializeField] private bool fog;
        [SerializeField] private Color fogColor = new Color(0.5f, 0.55f, 0.6f);
        [SerializeField, Range(0f, 0.1f)] private float fogDensity = 0.01f;

        [Header("Gameplay")]
        [Tooltip("Jarak pandang prajurit (tile) untuk fog of war.")]
        [SerializeField, Range(3, 20)] private int sightRangeTiles = 12;

        [Tooltip("Jam (0-23) mulai berlaku. Dipakai memilih waktu dari jam Geoscape.")]
        [SerializeField, Range(0, 23)] private int startHour = 7;

        public string DisplayName => displayName;
        public Vector3 SunEuler => sunEuler;
        public Color SunColor => sunColor;
        public float SunIntensity => sunIntensity;
        public float ShadowStrength => shadowStrength;
        public Color AmbientColor => ambientColor;
        public Color BackgroundColor => backgroundColor;
        public bool Fog => fog;
        public Color FogColor => fogColor;
        public float FogDensity => fogDensity;
        public int SightRangeTiles => sightRangeTiles;
        public int StartHour => startHour;

        public void Configure(string title, int hour, Vector3 euler, Color sun, float intensity, float shadows, Color ambient,
            Color background, bool useFog, Color fogTint, float density, int sight)
        {
            displayName = title;
            startHour = hour;
            sunEuler = euler;
            sunColor = sun;
            sunIntensity = intensity;
            shadowStrength = shadows;
            ambientColor = ambient;
            backgroundColor = background;
            fog = useFog;
            fogColor = fogTint;
            fogDensity = density;
            sightRangeTiles = sight;
        }
    }
}
