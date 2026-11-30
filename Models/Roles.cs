namespace MyCourse.Models;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Staff = "Staff";     // funcionários
    public const string Support = "Support"; // equipe de suporte
    public const string Student = "Student"; // alunos

    public static readonly string[] All = { Admin, Staff, Support, Student };
}
