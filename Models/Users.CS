using Microsoft.AspNetCore.Identity;

namespace MyCourse.Models
{
    public class Users : IdentityUser<Guid>
    {
        public Users(){} //para o identity
        public string ProfilePhoto { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public EducationalLevels? EducationalLevel { get; set; }
        public DateTime? BirthDate { get; set; }   // a idade é calculada a partir dela
        public Objectives? Objective { get; set; }
        public string City { get; set; } = string.Empty; //front
        public string State { get; set; } = string.Empty; //front
        public string Status { get; set; } = "Active";   // "Active" ou "Inactive"
    }
}