using System.Text;
using GlassDeck.Core;

// Thin wrapper: all behaviour lives in GlassDeck.Core.CliRunner so it can be
// tested cross-platform. Output is always one JSON object (see `describe`).
Console.OutputEncoding = Encoding.UTF8;
return CliRunner.Run(args, Console.Out, Console.Error);
