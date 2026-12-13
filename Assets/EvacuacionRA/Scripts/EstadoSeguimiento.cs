namespace EvacuacionRA
{
    /// <summary>
    /// v3 (AR Foundation): estado del seguimiento del celular, independiente del motor de RA.
    /// Lo calcula RouteProgressTracker a partir de ARSession.state y ARSession.notTrackingReason.
    /// </summary>
    public enum EstadoSeguimiento
    {
        Normal = 0,          // ARCore sigue la posición del celular
        Limitado = 1,        // iniciando, instalando ARCore o con un problema temporal (poca luz, movimiento brusco...)
        SinSeguimiento = 2,  // la sesión de RA no está corriendo
        NoCompatible = 3,    // el celular no es compatible con ARCore
        SinRA = 4            // v3.1: Modo sin RA (brújula/giroscopio + contador de pasos)
    }
}
