using System.Collections.Generic;

namespace Hdvbua.Models
{
    public class Voice
    {
        public string title { get; set; }
        public List<Season> folder { get; set; }
    }

    public class Season
    {
        public string title { get; set; }
        public List<Episode> folder { get; set; }
    }

    public class Episode
    {
        public string title { get; set; }
        public string file { get; set; }
        public string id { get; set; }
        public string poster { get; set; }
        public string subtitle { get; set; }
    }
} 