using System;
using System.Collections.Generic;
using System.Text;

namespace SeerPaletPanel.Models
{
    /// <param name="Name" > Logların bizim gördüğümüz adı</param>
    /// <param name="Port" > apide hangi portun çalışacağı</param>
    /// <param name="ApiNo" >apideki işlem numarası</param>

    public sealed record SeerEndpoint(string Name, int Port, ushort ApiNo);
}
