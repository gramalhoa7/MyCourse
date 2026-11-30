namespace MyCourse.Models;

// Uma tentativa de um aluno em uma questão de múltipla escolha.
// Guarda a letra escolhida e se estava certa NA HORA da resposta,
// para o histórico não mudar se a equipe editar o gabarito depois.
public class QuestionAnswers
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }
    public Users User { get; set; } = null!;

    public int QuestionId { get; set; }
    public Questions Question { get; set; } = null!;

    public char Letter { get; set; }
    public bool IsCorrect { get; set; }
    public DateTime AnsweredAt { get; set; } = DateTime.UtcNow;
}
