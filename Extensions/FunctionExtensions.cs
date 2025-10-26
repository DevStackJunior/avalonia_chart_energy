using System;
using System.Collections.Generic;

namespace Chart_Energy.Extensions
{
    public static class FunctionExtensions
    {
        public static IReadOnlyList<(string Label, Func<double, double> Fx)> GetBuiltInFunctions()
            => new (string, Func<double, double>)[]
            {
                ("f(x) = x²", x => x * x),
                ("f(x) = sin(x)", Math.Sin),
                ("f(x) = x * sin(x)", x => x * Math.Sin(x))
            };

        public static IEnumerable<(double X, double Y)> Sample(this Func<double, double> f, double start, double end, double step)
        {
            if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step), "Step must be > 0");
            if (end < start) yield break;

            for (double x = start; x <= end; x += step)
                yield return (x, f(x));
        }
    }
}
