using System;
using System.IO;
using UglyToad.PdfPig;

class Program
{
    static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: pdftext <input.pdf> <output.txt>");
            return 1;
        }
        var input = args[0];
        var output = args[1];
        try
        {
            using var pdf = PdfDocument.Open(input);
            using var writer = new StreamWriter(output);
            for (int i = 0; i < pdf.NumberOfPages; i++)
            {
                var page = pdf.GetPage(i + 1);
                var text = page.Text;
                writer.WriteLine(text);
            }
            Console.WriteLine("Extraction complete");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex);
            return 2;
        }
    }
}
