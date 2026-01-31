using System.Collections.Generic;

namespace Hdvbua.Models
{
    public class Serial
    {
        public string id { get; set; }

        public List<(string link, string quality)> links { get; set; }
    }
}
