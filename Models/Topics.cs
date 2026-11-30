namespace MyCourse.Models
{
    public class Branches
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public Matters Matter { get; set; }
        public List<Topics> Topic { get; set; } = new();   // opcional, só atalho
    }

    public class Topics
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int BranchId { get; set; }
        public Branches Branch { get; set; } = null!;
    }
}
