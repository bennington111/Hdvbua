using System.Collections.Generic;

namespace Hdvbua.Models
{
    public class Result
    {
        public List<Movie> movie { get; set; }
        public string foundTitle { get; set; }
        /// <summary>
        /// сезон, (перевод, серии)
        /// </summary>
        public Dictionary<string, List<Voice>> serial { get; set; }
        // Кандидати для ручного вибору
        public List<Candidate> candidates { get; set; }
    }

    public class Candidate
    {
        public string mainTitle { get; set; }
        public string origTitle { get; set; }
        public string year { get; set; }
        public string link { get; set; }
    }
}
