namespace MyCourse.Models;

public enum ContractStatus
{
    Pending = 0,    // aluno pediu o plano, pagamento ainda não confirmado
    Active = 1,     // pago: dá acesso enquanto não vencer
    Cancelled = 2
}

public class Contracts
{
    // Cria o contrato PENDENTE. Ainda não calcula datas: elas nascem quando o pagamento é confirmado.
    public Contracts(Guid userId, Plans plan)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        PlanId = plan.Id;
        Status = ContractStatus.Pending;
        PricePaid = plan.Price;          // guarda o preço da época da compra
        CreatedAt = DateTime.UtcNow;
    }

    // Chamado quando o pagamento é confirmado.
    // Vitalício fica com EndDate = null (sem data de fim), assim nada estoura.
    public void Activate(PlanTimeSpans timeSpan)
    {
        var now = DateTime.UtcNow;
        Status = ContractStatus.Active;
        PaidAt = now;
        StartDate = now;
        EndDate = timeSpan.IsLifetime ? null : now.Add(timeSpan.Duration);
    }

    // Dá acesso agora? (ativo e dentro do prazo)
    public bool IsCurrent(DateTime now) =>
        Status == ContractStatus.Active && (EndDate == null || EndDate > now);

    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Users User { get; set; } = null!;
    public int PlanId { get; set; }
    public Plans Plan { get; set; } = null!;
    public ContractStatus Status { get; set; }
    public decimal PricePaid { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }     // null = vitalício (ou ainda não pago)

    private Contracts() { }   // o EF Core usa este construtor
}
