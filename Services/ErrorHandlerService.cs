using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Chart_Energy.Services
{
    public class ErrorHandlerService
    {
        public string Printable(string message, Exception ex)
        {
            return $"{message}\nException Message: {ex.Message}\nStack Trace: {ex.StackTrace}";
        }
    }
}
