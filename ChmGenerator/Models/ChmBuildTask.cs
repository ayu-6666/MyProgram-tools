using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChmGenerator.Models
{
    public class ChmBuildTask
    {
        public string Title { get; set; } = "帮助文档";
        public string SourceFolder { get; set; } = string.Empty;
        public string OutputChmPath { get; set; } = string.Empty;
        public string DefaultTopic { get; set; } = string.Empty;
    }

    public class ChmBuildResult
    {
        public string Title { get; set; }
        public string OutputChmPath { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; }
        public TimeSpan Elapsed { get; set; }
    }

    public class HeadingAnchor
    {
        public int Level { get; set; }     // 1: h1, 2: h2, 3: h3
        public string Title { get; set; }
        public string AnchorId { get; set; }
    }
}
