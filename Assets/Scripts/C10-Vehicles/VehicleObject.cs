using JetBrains.Annotations;
using UnityEngine;

[System.Serializable]
public struct GearSettings 
{
    public string gearName;
    public float minSpeed;
    public float maxSpeed;
    public float acceleration;
}

[CreateAssetMenu(fileName = "VehicleObject", menuName = "Scriptable Objects/VehicleObject")]
public class VehicleObject : ScriptableObject
{
    
    [Header("Vehicle Stats")]

    public string vehicleName = "Twingo";

    [Header("Configuracion de Velocidad y Cambios")]
    public GearSettings[] gears = new GearSettings[] 
    {        
        new GearSettings { gearName = "Neutral", minSpeed = 0f, maxSpeed = 0f, acceleration = 0f },
        new GearSettings { gearName = "1st Gear", minSpeed = 0f, maxSpeed = 20f, acceleration = 5f },
        new GearSettings { gearName = "2nd Gear", minSpeed = 20f, maxSpeed = 40f, acceleration = 4f },
        new GearSettings { gearName = "3rd Gear", minSpeed = 40f, maxSpeed = 60f, acceleration = 3f },
        new GearSettings { gearName = "4th Gear", minSpeed = 60f, maxSpeed = 80f, acceleration = 2f },
        new GearSettings { gearName = "5th Gear", minSpeed = 80f, maxSpeed = 100f, acceleration = 1.5f }
    };

    [Header("Parámetros Físicos")]
    public float reverseMaxSpeed = 10f;
    public float turnSpeed = 70f;
    public float shiftDelay = 0.35f;
    public float engineBoggedPenalty = 8f;
}
