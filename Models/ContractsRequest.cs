using System.ComponentModel.DataAnnotations;

namespace MyCourse.Models;

public class ContractsRequest
{
    [Range(1, int.MaxValue)]
    public int PlanId { get; set; }
}
