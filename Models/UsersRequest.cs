namespace MyCourse.Models
{
    public class UsersRequest
    {
        public string? ProfilePhoto { get; set; }
        public string? Name { get; set; }
        public int? Age { get; set; }
        public EducationalLevels? EducationalLevel { get; set; }
        public DateTime? BirthDate { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
    }
}
