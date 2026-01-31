using Lampac;
using Lampac.Models.LITE;

namespace Hdvbua
{
    public class ModInit
    {
        public static OnlinesSettings HdvbUa;

        /// <summary>
        /// модуль загружен
        /// </summary>
        public static void loaded()
        {
            HdvbUa = new OnlinesSettings("HdvbUa", "eneyida.tv", streamproxy: false)
            {
                displayname = "HdvbUa"
            };

            // Выводить "уточнить поиск"
            AppInit.conf.online.with_search.Add("hdvbua");
        }
    }
}
