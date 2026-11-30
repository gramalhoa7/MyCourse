namespace MyCourse.Models;

public class PlansRequest
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    // Código do plano de pagamento (o objeto PlanTimeSpan não é enviado pelo front)
    public int PlanTimeSpanId { get; set; }
    // Matérias que o plano libera (pelo menos uma)
    public List<Matters> Matters { get; set; } = new();
    public bool Highlight { get; set; }
    public int? Order { get; set; }
}
