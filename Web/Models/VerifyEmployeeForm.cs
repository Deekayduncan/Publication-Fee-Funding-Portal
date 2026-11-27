using System.ComponentModel.DataAnnotations;

namespace Web.Models;

public sealed class VerifyEmployeeForm
{
    [Required(ErrorMessage = "Employee number is required.")]
    [Display(Name = "Employee number")]
    public string EmployeeNumber { get; set; } = "";

    [Required(ErrorMessage = "Date of birth is required.")]
    [DataType(DataType.Date)]
    [Display(Name = "Date of birth")]
    public DateOnly? DateOfBirth { get; set; }

    [Required(ErrorMessage = "Surname is required.")]
    [Display(Name = "Surname")]
    public string Surname { get; set; } = "";
}
