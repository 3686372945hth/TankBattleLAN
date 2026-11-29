using UnityEngine;

public class SfxManager : MonoBehaviour
{
    public static SfxManager singleton;

    [Header("外置音频（留空则自动加载 Resources/Audio，仍无则用内置合成音）")]
    public AudioClip shotClip;
    public AudioClip hitWallClip;
    public AudioClip hitSteelClip;
    public AudioClip hitTankClip;
    public AudioClip explosionClip;
    public AudioClip beepClip;
    public AudioClip goClip;

    [Tooltip("同时播放的音源数量，避免同帧音效互相截断")]
    public int sourceCount = 4;

    private AudioSource[] sources;
    private int sourceIndex;

    private AudioClip fallbackShot;
    private AudioClip fallbackHitWall;
    private AudioClip fallbackHitSteel;
    private AudioClip fallbackHitTank;
    private AudioClip fallbackExplosion;
    private AudioClip fallbackBeep;
    private AudioClip fallbackGo;

    public static void EnsureExists()
    {
        if (singleton == null)
        {
            GameObject go = new GameObject("SfxManager");
            go.AddComponent<SfxManager>();
        }
    }

    void Awake()
    {
        if (singleton != null && singleton != this)
        {
            Destroy(gameObject);
            return;
        }
        singleton = this;

        int count = Mathf.Max(1, sourceCount);
        sources = new AudioSource[count];
        for (int i = 0; i < count; i++)
        {
            AudioSource s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            sources[i] = s;
        }

        LoadResourcesClips();
        BuildFallbackClips();
    }

    void LoadResourcesClips()
    {
        if (shotClip == null) shotClip = Resources.Load<AudioClip>("Audio/shot");
        if (hitWallClip == null) hitWallClip = Resources.Load<AudioClip>("Audio/hit_wall");
        if (hitSteelClip == null) hitSteelClip = Resources.Load<AudioClip>("Audio/hit_steel");
        if (hitTankClip == null) hitTankClip = Resources.Load<AudioClip>("Audio/hit_tank");
        if (explosionClip == null) explosionClip = Resources.Load<AudioClip>("Audio/explosion");
        if (beepClip == null) beepClip = Resources.Load<AudioClip>("Audio/beep");
        if (goClip == null) goClip = Resources.Load<AudioClip>("Audio/go");
    }

    void BuildFallbackClips()
    {
        fallbackShot = MakeNoise(0.12f, 0.45f, 900f);
        fallbackHitWall = MakeNoise(0.10f, 0.40f, 1200f);
        fallbackHitSteel = MakeTone(0.08f, 1400f, 0.35f);
        fallbackHitTank = MakeNoise(0.20f, 0.50f, 500f);
        fallbackExplosion = MakeNoise(0.50f, 0.60f, 350f);
        fallbackBeep = MakeTone(0.15f, 880f, 0.40f);
        fallbackGo = MakeTone(0.35f, 660f, 0.50f);
    }

    AudioClip MakeNoise(float duration, float volume, float cutoff)
    {
        int rate = 44100;
        int samples = Mathf.CeilToInt(rate * duration);
        float[] data = new float[samples];
        float prev = 0f;
        float alpha = Mathf.Clamp(cutoff / rate, 0.01f, 0.5f);
        System.Random rng = new System.Random(20261125);

        for (int i = 0; i < samples; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            prev = Mathf.Lerp(prev, white, alpha);
            float env = Mathf.Pow(1f - (float)i / samples, 1.5f);
            data[i] = prev * volume * env;
        }

        AudioClip clip = AudioClip.Create("noise", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    AudioClip MakeTone(float duration, float freq, float volume)
    {
        int rate = 44100;
        int samples = Mathf.CeilToInt(rate * duration);
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            float env = Mathf.Pow(1f - (float)i / samples, 1.2f);
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * volume * env;
        }

        AudioClip clip = AudioClip.Create("tone", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    public void PlayShot(Vector3 pos)
    {
        Play(shotClip != null ? shotClip : fallbackShot);
    }

    public void PlayHit(HitKind kind, Vector3 pos)
    {
        switch (kind)
        {
            case HitKind.Wall: Play(hitWallClip != null ? hitWallClip : fallbackHitWall); break;
            case HitKind.Steel: Play(hitSteelClip != null ? hitSteelClip : fallbackHitSteel); break;
            case HitKind.Tank: Play(hitTankClip != null ? hitTankClip : fallbackHitTank); break;
            case HitKind.Base: Play(explosionClip != null ? explosionClip : fallbackExplosion); break;
        }
    }

    public void PlayExplosion()
    {
        Play(explosionClip != null ? explosionClip : fallbackExplosion);
    }

    public void PlayBeep()
    {
        Play(beepClip != null ? beepClip : fallbackBeep);
    }

    public void PlayGo()
    {
        Play(goClip != null ? goClip : fallbackGo);
    }

    void Play(AudioClip clip)
    {
        if (clip == null || sources == null || sources.Length == 0) return;

        sourceIndex = (sourceIndex + 1) % sources.Length;
        sources[sourceIndex].PlayOneShot(clip);
    }
}
