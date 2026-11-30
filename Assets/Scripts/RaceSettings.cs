using System.Collections.Generic;
using UnityEngine;

public enum Difficulty { Facil, Medio, Dificil }

/// Escolhas feitas no menu, passadas para a cena da corrida.
public static class RaceSettings
{
    public static bool HasSettings;
    public static List<GameObject> CarPrefabs = new List<GameObject>();
    public static int PlayerCarIndex;
    public static int Laps = 3;
    public static int Bots = 3;
    public static Difficulty Difficulty = Difficulty.Medio;
    public static int TrackIndex;
    public static string MenuSceneName = "Menu";

    public static string Label(Difficulty d) => d switch
    {
        Difficulty.Facil => "FÁCIL",
        Difficulty.Medio => "MÉDIO",
        _ => "DIFÍCIL"
    };
}
