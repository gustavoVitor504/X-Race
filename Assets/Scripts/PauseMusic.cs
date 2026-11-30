using UnityEngine;

/// Toca a música de pause enquanto o RaceManager estiver pausado.
/// A música da corrida (AudioSource comum) para sozinha com o AudioListener.pause.
public class PauseMusic : MonoBehaviour
{
    public AudioClip pauseClip;
    [Range(0f, 1f)] public float volume = 0.5f;

    RaceManager race;
    AudioSource src;
    bool wasPaused;

    void Awake()
    {
        src = gameObject.AddComponent<AudioSource>();
        src.clip = pauseClip;
        src.loop = true;
        src.volume = volume;
        src.playOnAwake = false;
        src.ignoreListenerPause = true;   // continua tocando com o jogo pausado
    }

    void Start() => race = FindFirstObjectByType<RaceManager>();

    void Update()
    {
        if (!race || race.Paused == wasPaused) return;
        wasPaused = race.Paused;

        if (wasPaused) src.Play();
        else src.Stop();
    }
}