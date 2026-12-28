using System.ComponentModel.DataAnnotations;
namespace ITServiceDeskApp.ViewModels.Operaciones;
public sealed class Inspection360Input
{
    [Required(ErrorMessage = "Selecciona una empresa.")]
    [RegularExpression("^(EQUINOX|HOLCIM)$", ErrorMessage = "Selecciona EQUINOX o HOLCIM.")]
    public string Company { get; set; } = "";
    [Required(ErrorMessage = "Selecciona un sitio."), StringLength(100)]
    public string Site { get; set; } = "";
    [Required, StringLength(160)] public string EquipmentCode { get; set; } = "";
    [Required, StringLength(80)] public string HeadPlate { get; set; } = "";
    [StringLength(160)] public string? TrailerCode { get; set; }
    [Required, StringLength(80)] public string TrailerPlate { get; set; } = "";
    [Required, StringLength(160)] public string DriverName { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
    public List<ITServiceDeskApp.Models.OperationalMasterRecord> Masters { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
    public List<string> InspectorOptions { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public Inspection360Uploads PhotoFiles { get; set; } = new();
    public List<string> RemovePhotoSlots { get; set; } = [];
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
    public List<Inspection360Photo> Photos { get; set; } = [];
    [Range(0, 99999999)] public decimal? Odometer { get; set; }
    [Required, StringLength(120)] public string Inspector { get; set; } = "";
    [StringLength(2000)] public string? Observations { get; set; }
    [StringLength(500)] public string? UnusualSituation { get; set; }
    public List<string> FailedItems { get; set; } = [];
    public List<string> PassedItems { get; set; } = [];
    public Dictionary<string,string> Dates { get; set; } = [];
    public Dictionary<string,string> Signatures { get; set; } = [];
}

public sealed class Inspection360Photo
{
    public string Slot { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string Base64 { get; set; } = "";
}

public sealed class Inspection360Uploads
{
    public IFormFile? Front { get; set; }
    public IFormFile? Left { get; set; }
    public IFormFile? Rear { get; set; }
    public IFormFile? Right { get; set; }
    public IFormFile? Operator { get; set; }

    public Dictionary<string, IFormFile> Selected() => new Dictionary<string, IFormFile?>
    {
        ["front"] = Front, ["left"] = Left, ["rear"] = Rear,
        ["right"] = Right, ["operator"] = Operator
    }.Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value!);
}
