namespace ITServiceDeskApp.Services;

public static class Inspection360Evidence
{
    public const int MaxPhotoBytes = 5 * 1024 * 1024;
    public const int MaxRequestBytes = 26 * 1024 * 1024;
    public static readonly string[] Sites = ["El Limón", "La Libertad", "San Benito", "PC-TRAWZACONS"];
    public static readonly string[] InspectorUserEmails =
    [
        "roldanzamora@trawzacons.com", "leslieantonioespinoza@trawzacons.com",
        "Espinozaleslieantonioespinoza@trawzacons.com", "ezamora@trawzacons.com"
    ];
    public static bool IsNamedInspector(string fullName, string email)
    {
        if (InspectorUserEmails.Contains(email.Trim(), StringComparer.OrdinalIgnoreCase)) return true;
        var name = OperationalMasterCatalog.Key("usuario", fullName).Split(' ', ':');
        return name.Contains("LESLIE") || (name.Contains("ZAMORA") &&
            (name.Contains("ROLDAN") || name.Contains("EDUARDO") ||
             (name.Contains("WALTER") && name.Contains("DAVID"))));
    }
    public static readonly string[] SiteUserEmails =
    [
        "coordinadorminalimon@trawzacons.com", "cordinadorminalimon@trawzacons.com",
        "coordinadorlaliberta@trawzacons.com", "yerlinrocha@trawzacons.com"
    ];
    public static readonly (string Key, string Label)[] Slots =
    [
        ("front", "Evidencia Lado Frontal"), ("left", "Lado Izquierdo"),
        ("rear", "Lado Trasero"), ("right", "Lado Derecho"), ("operator", "Evidencia Operador")
    ];

    // Detect the actual file format rather than trusting the browser's MIME type.
    public static string? ContentType(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) return "image/jpeg";
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}
