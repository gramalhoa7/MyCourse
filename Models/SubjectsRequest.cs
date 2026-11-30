using System.ComponentModel.DataAnnotations;

namespace MyCourse.Models;

public class SubjectsRequest
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Subject { get; set; } = string.Empty;
}
