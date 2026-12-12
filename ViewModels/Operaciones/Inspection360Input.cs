using System.ComponentModel.DataAnnotations;
namespace ITServiceDeskApp.ViewModels.Operaciones;
public sealed class Inspection360Input
{
    [Required(ErrorMessage = "Selecciona una empresa.")]
    [RegularExpression("^(EQUINOX|HOLCIM)$", ErrorMessage = "Selecciona EQUINOX o HOLCIM.")]
    public string Company { get; set; } = "";
    [Required, StringLength(160)] public string EquipmentCode { get; set; } = "";
    [Required, StringLength(80)] public string HeadPlate { get; set; } = "";
    [StringLength(160)] public string? TrailerCode { get; set; }
    [Required, StringLength(80)] public string TrailerPlate { get; set; } = "";
    [Required, StringLength(160)] public string DriverName { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
    public List<ITServiceDeskApp.Models.OperationalMasterRecord> Masters { get; set; } = [];
    [Range(0, 99999999)] public decimal? Odometer { get; set; }
    [Required, StringLength(120)] public string Inspector { get; set; } = "";
    [StringLength(2000)] public string? Observations { get; set; }
    [StringLength(500)] public string? UnusualSituation { get; set; }
    public List<string> FailedItems { get; set; } = [];
    public Dictionary<string,string> Dates { get; set; } = [];
    public Dictionary<string,string> Signatures { get; set; } = [];
}
