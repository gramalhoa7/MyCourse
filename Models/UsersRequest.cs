namespace MyCourse.Models;

// Dados que a própria pessoa pode editar no perfil.
// A foto NÃO vem aqui: ela é enviada por POST Profile/Photo.
// A idade também não: é calculada a partir da data de nascimento.
public class UsersRequest
{
    public string? Name { get; set; }
    public DateTime? BirthDate { get; set; }
    public EducationalLevels? EducationalLevel { get; set; }
    public Objectives? Objective { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? PhoneNumber { get; set; }
}
