/*
 * This keeps data sturcture for keeping the ray path data with grid number
 * This handles 5 colums CSV. 
 */
using UnityEngine;
using System.Collections.Generic;
using System;

// A plain data class, not a MonoBehaviour: it is created with `new` by the thousand on every dataset
// load, and a MonoBehaviour made that way makes Unity log a warning (with stack trace) each time.
[System.Serializable]
public class RayPathSet_v2
{
    [HideInInspector] public int RxNum;
    [HideInInspector] public float PowerNum;
    [HideInInspector] public string Interaction_Description;
    [HideInInspector] public int Total_Interactions_for_Path;
    [HideInInspector] public List<Vector3> PathPositions = new List<Vector3>();
    // intenal variable to keep the path positions index
    [HideInInspector] public int PathPositionsIdx;
    [HideInInspector] public float TotalPowerNum;
    // New CSV layout only: power (dBm) at each point of PathPositions - Tx, every
    // interaction, then Rx. Empty for files in the old layout.
    [HideInInspector] public List<float> PathPowers_dBm = new List<float>();
    // CSV file (no extension) this path was loaded from, so full and filtered sets (and each transmitter) can be told apart.
    [HideInInspector] public string SourceFile;
    // Heatmap CSVs only: RSS_dBm_path_arrival - the receiver's RSS once this path (and the ones
    // listed before it for the same receiver) has arrived. NaN when the column is absent.
    [HideInInspector] public float ArrivalPower_dBm = float.NaN;

    public void ParsePathPositionsString(string positionsString)
    {
        PathPositions.Clear();

        if (string.IsNullOrEmpty(positionsString))
        {
            Debug.LogWarning("Positions string is empty or null.");
            return;
        }

        string[] positionStrings = positionsString.Split(new string[] { ", " }, StringSplitOptions.RemoveEmptyEntries);

        foreach (string posStr in positionStrings)
        {
            string[] coords = posStr.Trim().Split(' ');

            if (coords.Length == 3)
            {
                if (float.TryParse(coords[0], out float x) &&
                    float.TryParse(coords[1], out float y) &&
                    float.TryParse(coords[2], out float z))
                {
                    PathPositions.Add(new Vector3(x, y, z));
                }
                else
                {
                    Debug.LogError($"Failed to parse coordinates: {posStr}");
                }
            }
            else
            {
                Debug.LogError($"Invalid number of coordinates ({coords.Length}) in position string: {posStr}");
            }
        }
    }
}
