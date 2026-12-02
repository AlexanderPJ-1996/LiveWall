using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace LiveWall.WPF;

// Procedimientos y variables generales
internal static class Genr
{
    // Retornar nombre de la aplicación
    internal static String AppName()
    {
        return Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? String.Empty;
    }
}
