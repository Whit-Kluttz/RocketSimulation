using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Altitude profile table for the mean wind (step 1). Each row gives wind speed and
/// direction at one altitude. Evaluate() interpolates between the two rows around a height.
/// Units: meters, m/s, degrees. Altitude is height above ground (world Y, ground at Y = 0).
/// Create one via Assets > Create > Wind > Wind Profile.
/// </summary>
[CreateAssetMenu(fileName = "WindProfile", menuName = "Wind/Wind Profile")]
public class WindProfile : ScriptableObject
{
    [Serializable]
    public struct Row
    {
        [Tooltip("Height above ground in meters.")]
        [Min(0f)] public float altitude;

        [Tooltip("Wind speed in m/s.")]
        [Min(0f)] public float speed;

        [Tooltip("Direction the wind blows TOWARD, as a yaw in degrees. 0 = toward +Z, 90 = toward +X.")]
        public float directionDegrees;
    }

    [Tooltip("Rows of the table. Keep them in ascending altitude order (use the context menu to sort). Below the first row and above the last row, the nearest row's values are used.")]
    public List<Row> rows = new List<Row>
    {
        new Row { altitude = 0f, speed = 0f, directionDegrees = 0f },
        new Row { altitude = 100f, speed = 0f, directionDegrees = 0f },
    };

    void OnEnable() => SortRows();

    [ContextMenu("Sort rows by altitude")]
    void SortRows()
    {
        if (rows != null) rows.Sort((a, b) => a.altitude.CompareTo(b.altitude));
    }

    /// <summary>Wind speed (m/s) and direction (degrees, blowing toward) at an altitude in meters.</summary>
    public void Evaluate(float altitude, out float speed, out float directionDegrees)
    {
        speed = 0f;
        directionDegrees = 0f;

        int count = rows != null ? rows.Count : 0;
        if (count == 0) return;

        Row first = rows[0];
        Row last = rows[count - 1];

        if (count == 1 || altitude <= first.altitude)
        {
            speed = first.speed;
            directionDegrees = first.directionDegrees;
            return;
        }
        if (altitude >= last.altitude)
        {
            speed = last.speed;
            directionDegrees = last.directionDegrees;
            return;
        }

        // Find the first row above the altitude; the row before it is the lower bound.
        int upper = 1;
        while (upper < count - 1 && rows[upper].altitude < altitude) upper++;

        Row lo = rows[upper - 1];
        Row hi = rows[upper];
        float span = hi.altitude - lo.altitude;
        float t = span > 0f ? (altitude - lo.altitude) / span : 0f;

        speed = Mathf.Lerp(lo.speed, hi.speed, t);
        // LerpAngle takes the short way around, so 350 -> 10 doesn't swing through 180.
        directionDegrees = Mathf.LerpAngle(lo.directionDegrees, hi.directionDegrees, t);
    }
}