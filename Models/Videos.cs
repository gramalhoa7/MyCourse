namespace MyCourse.Models
{
    public class Videos
    {
        public Videos(string title, string description, int order, string url, int topicId)
        {
            Title = title;
            Description = description;
            Order = order;
            Url = url;
            TopicId = topicId;
            
            Id = Guid.NewGuid();
        }
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public double Duration { get; set; }
        public int Order { get; set; }
        public string Url { get; set; } = string.Empty;
        public int TopicId { get; set; }
        public Topics Topic { get; set; } = null!;
    }
}
