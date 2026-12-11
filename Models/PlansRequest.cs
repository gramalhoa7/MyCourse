using System.ComponentModel.DataAnnotations;

namespace MyCourse.Models;

public class PlansRequest
{
    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(2000)]
    public string Description { get; set; } = string.Empty;

    [Range(0, 1_000_000)]
    public decimal Price { get; set; }

    // Código do plano de pagamento (o objeto PlanTimeSpan não é enviado pelo front)
    [Range(1, int.MaxValue)]
    public int PlanTimeSpanId { get; set; }

    // Matérias que o plano libera (pelo menos uma)
    [MinLength(1)]
    public List<Matters> Matters { get; set; } = new();

    public bool Highlight { get; set; }
    public int? Order { get; set; }
}
