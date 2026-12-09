using UnityEngine;

public class RocketManager : MonoBehaviour
{
    [Header("Rocket Script References")]
    public Weathercock weathercock;
    public Propulsion propulsion;

    public void FixedUpdate()
    {
        weathercock.HandleWeatherCocking();
        propulsion.ActivatePropulsion();
    }
}
