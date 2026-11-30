using UnityEngine;

public class Coin : MonoBehaviour
{
    public int value = 10;
    public AudioClip pickupSound;

    public static int Score;
    public static event System.Action<int> OnScoreChanged;

    void OnTriggerEnter(Collider other)
    {
        var car = other.GetComponentInParent<CarController>();
        if (car == null || car.isAI) return;

        Score += value;
        OnScoreChanged?.Invoke(Score);

        if (pickupSound)
            AudioSource.PlayClipAtPoint(pickupSound, transform.position);

        Destroy(gameObject);
    }
}