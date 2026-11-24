using UnityEngine;

/// Короткі 3D-звуки з випадковою висотою тону — щоб десятий удар сокирою не звучав як перший.
/// (AudioSource.PlayClipAtPoint висоту тону міняти не вміє.)
public static class FireAudio
{
    public static void PlayAt(AudioClip clip, Vector3 pos, float volume = 1f, float pitchVariation = 0.1f)
    {
        if (!clip) return;
        var go = new GameObject("SFX_" + clip.name);
        go.transform.position = pos;
        var a = go.AddComponent<AudioSource>();
        a.clip = clip;
        a.volume = volume;
        a.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        a.spatialBlend = 1f;
        a.minDistance = 2f;
        a.maxDistance = 30f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.1f, a.pitch) + 0.1f);
    }

    /// Луп, що не обривається: гучність плавно їде до target, на нулі — Stop.
    /// fadeIn/fadeOut — секунди на повний перехід 0↔1.
    public static void Drive(AudioSource a, float target, float fadeIn = 0.08f, float fadeOut = 0.35f)
    {
        if (!a || !a.clip) return;
        float speed = 1f / Mathf.Max(0.01f, target > a.volume ? fadeIn : fadeOut);
        if (target > 0.001f && !a.isPlaying)
        {
            a.volume = 0f;
            a.time = Random.Range(0f, a.clip.length * 0.5f); // не завжди з того самого "вдиху"
            a.Play();
        }
        a.volume = Mathf.MoveTowards(a.volume, target, speed * Time.deltaTime);
        if (a.volume <= 0.001f && target <= 0.001f && a.isPlaying) a.Stop();
    }
}
