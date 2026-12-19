// (2026-12-16, o pedido 417) Apenas os efeitos do instante, recalculados pelo servidor.
using System.Text.Json.Serialization;

namespace Jandirus.Core.Stats;

public sealed partial class Fighter
{
	[JsonIgnore] public double KiCampo417;
	[JsonIgnore] public double PesoCampo417;
}
