namespace MyCourse.Models
{
    public class Plans
    {
        public Plans(string name, string description, decimal price, int planTimeSpanId, bool highlight, int? order)
        {
            Name = name;
            Description = description;
            Price = price;
            PlanTimeSpanId = planTimeSpanId;
            Highlight = highlight;
            Order = order;
        }
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal Price { get; set; }
        //Código do plano de pagamento
        public int PlanTimeSpanId { get; set; }
        public PlanTimeSpans PlanTimeSpan { get; set; } = null!;
        public bool Highlight { get; set; } 
        public int? Order { get; set; } 
        public bool Status { get; set; } = true;

        // Matérias que o plano libera (ex: um plano só de Física tem uma linha aqui)
        public List<PlanMatters> PlanMatters { get; set; } = new();
    }
    public class PlanTimeSpans
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public TimeSpan Duration { get; set; }

        // Plano vitalício: guardamos uma duração gigante (TimeSpan.MaxValue) e tratamos como "sem fim".
        // Não vira coluna no banco, é só uma conta feita na hora.
        public bool IsLifetime => Duration >= TimeSpan.FromDays(36500);
    }
    public class PlanMatters
    {
        public int Id { get; set; }
        public int PlanId { get; set; }
        public Plans Plan { get; set; } = null!;
        public Matters Matter { get; set; }
    }
}