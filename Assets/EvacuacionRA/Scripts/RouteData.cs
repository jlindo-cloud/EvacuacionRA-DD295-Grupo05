using System;
using System.Collections.Generic;

namespace EvacuacionRA
{
    /// <summary>Un punto de interés (POI) de la ruta, tal como viene en RutaEvacuacion.json.</summary>
    [Serializable]
    public class POIData
    {
        public string id;            // "POI_1"
        public string nombre;        // "Señal de evacuación (Laboratorio)"
        public float posX;           // metros, relativo a POI_1
        public float posZ;           // metros, relativo a POI_1 (+Z = hacia la puerta)
        public string instruccion;   // texto del tramo que EMPIEZA en este POI (el último = mensaje de llegada)
    }

    /// <summary>Raíz del JSON v3.</summary>
    [Serializable]
    public class RutaData
    {
        public float distanciaEntreFlechas = 1.25f;
        public float alturaFlechas = 0.05f;
        public List<POIData> pois;
    }
}
