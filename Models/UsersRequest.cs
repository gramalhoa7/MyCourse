namespace MyCourse.Models
{
    public class UsersRequest
    {
        public string? ProfilePhoto { get; set; }
        public string? Name { get; set; }
        public int? Age { get; set; } //tirar e colocar função para achar a idade conforme a data de nascimento
        public EducationalLevels? EducationalLevel { get; set; }
        public DateTime? BirthDate { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
    }
}
