using System.ComponentModel.DataAnnotations;

namespace MyCourse.Models
{
    public class VideosRequest
    {
        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(5000)]
        public string? Description { get; set; }

        public int Order { get; set; }

        [Required, StringLength(2000)]
        public string Url { get; set; } = string.Empty;

        [Range(1, int.MaxValue)]
        public int TopicId { get; set; }
    }
}
