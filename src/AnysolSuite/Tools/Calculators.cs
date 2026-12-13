using System.Globalization;
using System.Text;

namespace AnysolSuite.Tools;

/// <summary>Everyday calculators. Money is shown in Indian digit grouping (1,00,000) with the ₹ sign.</summary>
public static class Calculators
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Indian grouping: 12,34,567.89</summary>
    public static string Inr(double v, int decimals = 2)
    {
        var neg = v < 0;
        var s = Math.Abs(Math.Round(v, decimals)).ToString("F" + decimals, Inv);
        var parts = s.Split('.');
        var whole = parts[0];
        if (whole.Length > 3)
        {
            var last3 = whole[^3..];
            var rest = whole[..^3];
            var sb = new StringBuilder();
            for (var i = 0; i < rest.Length; i++)
            {
                if (i > 0 && (rest.Length - i) % 2 == 0) sb.Append(',');
                sb.Append(rest[i]);
            }
            whole = sb + "," + last3;
        }
        return (neg ? "-" : "") + "₹" + whole + (parts.Length > 1 ? "." + parts[1] : "");
    }

    public static string Gst(ToolContext c)
    {
        var amount = c.Num("amount", double.NaN, 0, 1e13);
        if (double.IsNaN(amount) || amount <= 0) throw new ToolException("Enter the amount.");
        var rate = c.Num("rate", 18, 0, 100);
        var inclusive = c.Str("mode", "add") == "remove";
        var inter = c.Str("supply", "intra") == "inter";
        var cess = c.Num("cess", 0, 0, 300);
        double net, tax, cessAmt;
        if (inclusive)
        {
            net = amount / (1 + (rate + cess) / 100);
            tax = net * rate / 100;
            cessAmt = net * cess / 100;
        }
        else
        {
            net = amount;
            tax = net * rate / 100;
            cessAmt = net * cess / 100;
        }
        var gross = net + tax + cessAmt;
        var sb = new StringBuilder();
        sb.AppendLine(inclusive ? $"Removing {rate:0.##}% GST from {Inr(amount)}" : $"Adding {rate:0.##}% GST to {Inr(amount)}").AppendLine();
        sb.AppendLine($"Taxable value (before GST)   {Inr(net),18}");
        if (inter) sb.AppendLine($"IGST {Pad($"@ {rate:0.##}%", 24)}{Inr(tax),18}");
        else
        {
            sb.AppendLine($"CGST {Pad($"@ {rate / 2:0.###}%", 24)}{Inr(tax / 2),18}");
            sb.AppendLine($"SGST / UTGST {Pad($"@ {rate / 2:0.###}%", 16)}{Inr(tax / 2),18}");
        }
        if (cess > 0) sb.AppendLine($"Compensation cess {Pad($"@ {cess:0.##}%", 11)}{Inr(cessAmt),18}");
        sb.AppendLine($"Total GST                    {Inr(tax + cessAmt),18}");
        sb.AppendLine($"Total amount (with GST)      {Inr(gross),18}");
        sb.AppendLine().AppendLine(inter ? "Inter-state supply: IGST applies." : "Intra-state supply: tax splits equally into CGST and SGST/UTGST.");
        return c.WriteText("gst.txt", sb.ToString());
    }

    private static string Pad(string s, int w) => s.PadRight(w);

    public static string Emi(ToolContext c)
    {
        var principal = c.Num("principal", double.NaN, 0, 1e12);
        if (double.IsNaN(principal) || principal <= 0) throw new ToolException("Enter the loan amount.");
        var annual = c.Num("rate", 9, 0, 60);
        var tenure = c.Num("tenure", 5, 0, 600);
        var months = (int)Math.Round(c.Str("unit", "years") == "months" ? tenure : tenure * 12);
        if (months < 1 || months > 600) throw new ToolException("The loan term must be between 1 month and 50 years.");
        var r = annual / 12 / 100;
        var emi = r == 0 ? principal / months : principal * r * Math.Pow(1 + r, months) / (Math.Pow(1 + r, months) - 1);
        var total = emi * months;
        var sb = new StringBuilder();
        sb.AppendLine($"Loan amount       {Inr(principal),18}");
        sb.AppendLine($"Interest rate     {annual,17:0.##}% a year");
        sb.AppendLine($"Term              {months,15} months ({months / 12} years {months % 12} months)").AppendLine();
        sb.AppendLine($"Monthly EMI       {Inr(emi),18}");
        sb.AppendLine($"Total interest    {Inr(total - principal),18}");
        sb.AppendLine($"Total payment     {Inr(total),18}");
        sb.AppendLine($"Interest share    {(total > 0 ? (total - principal) / total * 100 : 0),17:0.0}%").AppendLine();
        sb.AppendLine("Year   Principal paid      Interest paid     Balance at year end");
        var balance = principal;
        for (var y = 0; y * 12 < months; y++)
        {
            double pp = 0, ip = 0;
            for (var mth = 0; mth < 12 && y * 12 + mth < months; mth++)
            {
                var interest = balance * r;
                var princ = Math.Min(emi - interest, balance);
                ip += interest;
                pp += princ;
                balance -= princ;
            }
            sb.AppendLine($"{y + 1,4}   {Inr(pp),16}   {Inr(ip),16}   {Inr(Math.Max(0, balance)),18}");
        }
        return c.WriteText("emi.txt", sb.ToString());
    }

    private static DateOnly Date(ToolContext c, string name, string what)
    {
        var s = c.Str(name).Trim();
        if (s.Length == 0) throw new ToolException($"Enter {what}.");
        string[] formats = ["yyyy-MM-dd", "dd-MM-yyyy", "dd/MM/yyyy", "d/M/yyyy", "d-M-yyyy", "dd.MM.yyyy", "yyyy/MM/dd"];
        if (DateOnly.TryParseExact(s, formats, Inv, DateTimeStyles.None, out var d)) return d;
        throw new ToolException($"'{s}' isn't a date I can read. Use a date like 2026-03-31 or 31/03/2026.");
    }

    private static string Long(DateOnly d) => d.ToString("dddd, d MMMM yyyy", Inv);

    public static string DateCalc(ToolContext c)
    {
        var sb = new StringBuilder();
        switch (c.Str("mode", "between"))
        {
            case "age":
            {
                var birth = Date(c, "date1", "the date of birth");
                var on = c.Str("date2").Trim().Length > 0 ? Date(c, "date2", "the date") : DateOnly.FromDateTime(DateTime.Today);
                if (on < birth) throw new ToolException("The date of birth is after the other date.");
                var (y, m, d) = Ymd(birth, on);
                sb.AppendLine($"Age: {y} years, {m} months, {d} days").AppendLine();
                sb.AppendLine($"That's {on.DayNumber - birth.DayNumber:N0} days, or about {(on.DayNumber - birth.DayNumber) / 7:N0} weeks.");
                var next = new DateOnly(on.Year, birth.Month, Math.Min(birth.Day, DateTime.DaysInMonth(on.Year, birth.Month)));
                if (next <= on) next = new DateOnly(on.Year + 1, birth.Month, Math.Min(birth.Day, DateTime.DaysInMonth(on.Year + 1, birth.Month)));
                sb.AppendLine($"Next birthday: {Long(next)} ({next.DayNumber - on.DayNumber} days away), turning {y + 1}.");
                sb.AppendLine($"Born on a {birth.DayOfWeek}.");
                break;
            }
            case "add":
            {
                var start = Date(c, "date1", "the start date");
                var n = c.Int("amount", 30, -100_000, 100_000);
                var unit = c.Str("unit", "days");
                DateOnly result;
                try
                {
                    result = unit switch
                    {
                        "weeks" => start.AddDays(n * 7), "months" => start.AddMonths(n), "years" => start.AddYears(n),
                        "workdays" => AddWorkdays(start, n), _ => start.AddDays(n),
                    };
                }
                catch (ArgumentOutOfRangeException) { throw new ToolException("That date is out of range."); }
                sb.AppendLine($"{Long(start)} {(n < 0 ? "minus" : "plus")} {Math.Abs(n)} {(unit == "workdays" ? "working days" : unit)}").AppendLine();
                sb.AppendLine($"= {Long(result)}");
                break;
            }
            default:
            {
                var a = Date(c, "date1", "the start date");
                var b = Date(c, "date2", "the end date");
                if (b < a) (a, b) = (b, a);
                var days = b.DayNumber - a.DayNumber;
                var (y, m, d) = Ymd(a, b);
                var work = 0;
                for (var x = a; x < b; x = x.AddDays(1)) if (x.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) work++;
                sb.AppendLine($"From {Long(a)}").AppendLine($"to   {Long(b)}").AppendLine();
                sb.AppendLine($"{y} years, {m} months, {d} days");
                sb.AppendLine($"{days:N0} days ({days / 7:N0} weeks and {days % 7} days)");
                sb.AppendLine($"{days + 1:N0} days if you count both the start and end dates");
                sb.AppendLine($"{work:N0} working days (Monday to Friday, end date not counted)");
                break;
            }
        }
        return c.WriteText("dates.txt", sb.ToString());
    }

    private static DateOnly AddWorkdays(DateOnly d, int n)
    {
        var step = Math.Sign(n);
        for (var left = Math.Abs(n); left > 0;)
        {
            d = d.AddDays(step);
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) left--;
        }
        return d;
    }

    private static (int Y, int M, int D) Ymd(DateOnly a, DateOnly b)
    {
        var months = (b.Year - a.Year) * 12 + b.Month - a.Month;
        if (b.Day < a.Day) months--;
        var anchor = a.AddMonths(months);
        return (months / 12, months % 12, b.DayNumber - anchor.DayNumber);
    }

    public static string Percentage(ToolContext c)
    {
        var a = c.Num("a", double.NaN);
        var b = c.Num("b", double.NaN);
        if (double.IsNaN(a) || double.IsNaN(b)) throw new ToolException("Enter both numbers.");
        string F(double v) => v.ToString("#,0.####", Inv);
        var line = c.Str("mode", "of") switch
        {
            "what" => b == 0 ? throw new ToolException("The second number can't be zero.") : $"{F(a)} is {F(a / b * 100)}% of {F(b)}",
            "change" => a == 0 ? throw new ToolException("The starting value can't be zero.")
                : $"From {F(a)} to {F(b)} is a {((b - a) >= 0 ? "increase" : "decrease")} of {F(Math.Abs((b - a) / a * 100))}% ({(b - a >= 0 ? "+" : "-")}{F(Math.Abs(b - a))})",
            "increase" => $"{F(b)} increased by {F(a)}% = {F(b * (1 + a / 100))}",
            "decrease" => $"{F(b)} decreased by {F(a)}% = {F(b * (1 - a / 100))}",
            "margin" => b == 0 ? throw new ToolException("The selling price can't be zero.")
                : $"Cost {F(a)}, selling price {F(b)}\nProfit {F(b - a)}\nMargin {F((b - a) / b * 100)}% of the selling price\nMarkup {(a == 0 ? "n/a" : F((b - a) / a * 100) + "% on cost")}",
            _ => $"{F(a)}% of {F(b)} = {F(a / 100 * b)}",
        };
        return c.WriteText("percentage.txt", line + "\n");
    }

    // ------------------------------------------------------------ unit converter

    public static readonly Dictionary<string, (string Label, (string Id, string Name, double Factor)[] Units)> Units = new()
    {
        ["length"] = ("Length", [("mm", "Millimetre", 0.001), ("cm", "Centimetre", 0.01), ("m", "Metre", 1), ("km", "Kilometre", 1000),
            ("in", "Inch", 0.0254), ("ft", "Foot", 0.3048), ("yd", "Yard", 0.9144), ("mi", "Mile", 1609.344), ("nmi", "Nautical mile", 1852)]),
        ["mass"] = ("Weight", [("mg", "Milligram", 1e-6), ("g", "Gram", 0.001), ("kg", "Kilogram", 1), ("t", "Tonne", 1000),
            ("quintal", "Quintal", 100), ("oz", "Ounce", 0.028349523125), ("lb", "Pound", 0.45359237), ("st", "Stone", 6.35029318), ("tola", "Tola", 0.0116638038)]),
        ["temperature"] = ("Temperature", [("c", "Celsius", 0), ("f", "Fahrenheit", 0), ("k", "Kelvin", 0)]),
        ["area"] = ("Area", [("m2", "Square metre", 1), ("km2", "Square kilometre", 1e6), ("ft2", "Square foot", 0.09290304), ("yd2", "Square yard", 0.83612736),
            ("acre", "Acre", 4046.8564224), ("ha", "Hectare", 10000), ("cent", "Cent", 40.468564224), ("guntha", "Guntha", 101.17141056), ("mi2", "Square mile", 2589988.110336)]),
        ["volume"] = ("Volume", [("ml", "Millilitre", 0.001), ("l", "Litre", 1), ("m3", "Cubic metre", 1000), ("tsp", "Teaspoon (US)", 0.00492892159375),
            ("tbsp", "Tablespoon (US)", 0.01478676478125), ("cup", "Cup (US)", 0.2365882365), ("floz", "Fluid ounce (US)", 0.0295735295625),
            ("gal", "Gallon (US)", 3.785411784), ("ukgal", "Gallon (UK)", 4.54609), ("ft3", "Cubic foot", 28.316846592)]),
        ["speed"] = ("Speed", [("mps", "Metres per second", 1), ("kmh", "Kilometres per hour", 1 / 3.6), ("mph", "Miles per hour", 0.44704),
            ("kn", "Knot", 1852 / 3600.0), ("fps", "Feet per second", 0.3048)]),
        ["data"] = ("Data size", [("b", "Byte", 1), ("kb", "Kilobyte (1000)", 1e3), ("mb", "Megabyte (1000²)", 1e6), ("gb", "Gigabyte (1000³)", 1e9),
            ("tb", "Terabyte (1000⁴)", 1e12), ("kib", "Kibibyte (1024)", 1024), ("mib", "Mebibyte (1024²)", 1048576), ("gib", "Gibibyte (1024³)", 1073741824),
            ("tib", "Tebibyte (1024⁴)", 1099511627776), ("bit", "Bit", 0.125)]),
        ["time"] = ("Time", [("ms", "Millisecond", 0.001), ("s", "Second", 1), ("min", "Minute", 60), ("h", "Hour", 3600), ("d", "Day", 86400),
            ("wk", "Week", 604800), ("mo", "Month (average)", 2629746), ("yr", "Year (365.25 days)", 31557600)]),
        ["energy"] = ("Energy", [("j", "Joule", 1), ("kj", "Kilojoule", 1000), ("cal", "Calorie", 4.184), ("kcal", "Kilocalorie", 4184),
            ("wh", "Watt-hour", 3600), ("kwh", "Kilowatt-hour (unit)", 3.6e6), ("btu", "BTU", 1055.05585262)]),
        ["pressure"] = ("Pressure", [("pa", "Pascal", 1), ("kpa", "Kilopascal", 1000), ("bar", "Bar", 1e5), ("psi", "PSI", 6894.757293168),
            ("atm", "Atmosphere", 101325), ("mmhg", "mmHg", 133.322387415)]),
    };

    public static string Convert(ToolContext c)
    {
        var cat = c.Str("category", "length");
        if (!Units.TryGetValue(cat, out var def)) cat = "length";
        def = Units[cat];
        var value = c.Num("value", double.NaN);
        if (double.IsNaN(value)) throw new ToolException("Enter the value to convert.");
        var from = c.Str($"from_{cat}", def.Units[0].Id);
        var unit = def.Units.FirstOrDefault(u => u.Id == from);
        if (unit.Id is null) unit = def.Units[0];
        var sb = new StringBuilder();
        sb.AppendLine($"{Fmt(value)} {unit.Name.ToLowerInvariant()}{(Math.Abs(value) == 1 ? "" : "s")} =").AppendLine();
        foreach (var u in def.Units)
        {
            if (u.Id == unit.Id) continue;
            var v = cat == "temperature" ? Temp(value, unit.Id, u.Id) : value * unit.Factor / u.Factor;
            sb.AppendLine($"{Fmt(v),24}  {u.Name}");
        }
        return c.WriteText("conversion.txt", sb.ToString());
    }

    private static double Temp(double v, string from, string to)
    {
        var k = from switch { "c" => v + 273.15, "f" => (v - 32) * 5 / 9 + 273.15, _ => v };
        return to switch { "c" => k - 273.15, "f" => (k - 273.15) * 9 / 5 + 32, _ => k };
    }

    private static string Fmt(double v)
    {
        if (v == 0) return "0";
        var a = Math.Abs(v);
        if (a >= 1e15 || a < 1e-6) return v.ToString("0.######E+0", Inv);
        var digits = Math.Max(0, 8 - (int)Math.Floor(Math.Log10(a)) - 1);
        return Math.Round(v, Math.Min(digits, 10)).ToString("#,0.##########", Inv);
    }
}
