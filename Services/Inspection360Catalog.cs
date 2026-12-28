namespace ITServiceDeskApp.Services;
public static class Inspection360Catalog
{
    public static string ResolveHeadPlate(string company, string equipmentCode, string? registeredPlate)
    {
        if (!string.Equals(company, "HOLCIM", StringComparison.OrdinalIgnoreCase)) return registeredPlate ?? "";
        var plate = string.IsNullOrWhiteSpace(registeredPlate) ? equipmentCode.Trim() : registeredPlate.Trim();
        if (plate.Length > 2 && plate.StartsWith("NM", StringComparison.OrdinalIgnoreCase) &&
            plate[2..].All(char.IsAsciiDigit))
            return plate[1..].ToUpperInvariant();
        return registeredPlate?.Trim() ?? "";
    }

    public static bool CanManage(System.Security.Claims.ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (ITServiceDeskApp.Security.UserAccessProfiles.IsAdministrator(user.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value) ||
         (ITServiceDeskApp.Security.UserAccessProfiles.Resolve(user) is null && user.IsInRole("Administrator")));
    public static bool CanSave(System.Security.Claims.ClaimsPrincipal user) =>
        OperationalFleetBoard.CanManage(user) || ITServiceDeskApp.Security.UserAccessProfiles.CanCompleteHsDocuments(user);
    public sealed record Zone(int Id, string Name, string[] Items, double X, double Y, double Step);
    public static IReadOnlyList<Zone> Zones { get; } =
    [
        new(1, "Lado delantero izquierdo del cabezal",
            ["Nivel del Agua.", "Llanta delantera izquierda (≥ 5 mm).", "Mangueras.", "Correas.", "Fugas."], 4.3, 50.1, 1.85),
        new(2, "Frente del cabezal",
            ["Luces.", "Parabrisas.", "Limpia parabrisas.", "Luz circulina."], 4.3, 33.5, 1.85),
        new(3, "Lado delantero derecho del cabezal",
            ["Nivel de líquido para limpiaparabrisas.", "Llanta delantera derecha (≥ 5 mm).", "Seguro de la tornamesa.", "Chimbos (drenados) si tiene."], 4.0, 21.3, 1.85),
        new(4, "Lateral derecho del remolque",
            ["Llantas laterales derechas (≥ 3 mm).", "Cintas reflectivas.", "Suspensión.", "Tuercas.", "Resortes o bolsa de aire.", "Revisión de chasis.", "Luces laterales.", "Botella de levante (sin derrames).", "Manguera del sistema de levante 4000PSI.", "Nivel aceite del tanque de botella."], 29.0, 21.8, 1.86),
        new(5, "Parte trasera del remolque",
            ["Luces traseras.", "Placa.", "Lona o carpa.", "Cintas reflectivas.", "Trabas.", "Seguro de la compuerta.", "Loderas.", "Orejas para colocar marchamos.", "Alarma de retroceso."], 53.8, 21.6, 1.86),
        new(6, "Lateral izquierdo del remolque",
            ["Llantas laterales izquierdo (≥ 3 mm).", "Cintas reflectivas.", "Suspensión.", "Tuercas.", "Resortes o bolsa de aire.", "Patos o embanques.", "Estructura de la góndola.", "Luces laterales."], 29.9, 71.9, 1.87),
        new(7, "Interior de la cabina",
            ["Función de tapones de ruedas.", "Función de los limpiaparabrisas.", "Espejos retrovisores.", "Bocina o pito.", "Indicador del nivel de velocidad.", "Indicador de presión de aire.", "Alarma de retroceso (audible).", "Cinturón.", "Funcionamiento del aire acondicionado.", "GPS / Cámara.", "Estado del asiento (buen estado con amortiguador)."], 4.0, 68.2, 1.85),
        new(8, "Revisar semanal",
            ["Extintor.", "Batería.", "Botiquín de Primeros Auxilios.", "4 conos.", "2 cuñas.", "Código legible.", "Kit antiderrame.", "Documentos."], 75.5, 24.0, 0),
        new(9, "EPP",
            ["Casco con barbiquejo.", "Lentes.", "Chaleco.", "Guantes", "Zapatos de seguridad.", "Uniforme."], 87.2, 25.4, 0)
    ];
    public static HashSet<string> ItemIds => Zones.SelectMany(z => z.Items.Select((_, i) => $"{z.Id}-{i}")).Append("10-0").ToHashSet();
}
