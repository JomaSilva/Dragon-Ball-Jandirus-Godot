using System.Text.Json.Serialization;

namespace Jandirus.Core.Stats;

// (2026-12-16, o pedido 417) Os contadores pertencem ao personagem e sobrevivem a saida e ao rebolo do relogio de etapa.
public sealed partial class Fighter
{
	public double bpConquistado417, atividade417, preparo417;
	public bool agua417, guru417, terra417;
	public int porunga417;
	public string par417 = "", pacto417 = "", nomeDoPar417 = "";
	public long trocaDoPar417;

	[JsonIgnore] public bool EnsinoExclusivo417 => bpConquistado417 >= 75_000 && atividade417 >= 7200;
	[JsonIgnore] public double Treino417 => 1 + (agua417 ? 0.05 : 0) + (guru417 ? 0.10 : 0);
	[JsonIgnore] public double Atributos417 => terra417 ? 1.08 : 1;
	[JsonIgnore] public double Porunga417 => 1 + 0.04 * Math.Clamp(porunga417, 0, 5);
	[JsonIgnore] public double Vida417 => Porunga417 + (agua417 ? 0.05 : 0);
	[JsonIgnore] public double Ki417 => Vida417 + (guru417 ? 0.10 : 0);
	[JsonIgnore] public double Carga417 => guru417 ? 1.20 : 1;

	// (2026-12-16, o pedido 417) A magia efetiva determina o teto. Com pressa, perde-se a parte do bonus que nao amadureceu.
	public const double TempoDePreparo417 = 6 * 3600;
	[JsonIgnore] public double Pronto417 => Math.Clamp(preparo417 / TempoDePreparo417, 0, 1);
	[JsonIgnore] public double Maximo417 => 1.5 + 2 * Math.Clamp((Emagiskill - 1) / 4, 0, 1);
	[JsonIgnore] public double Liberacao417 => 1.5 + (Maximo417 - 1.5) * Pronto417;

	public void ContarAtividade417(double segundos)
	{
		if (!_treinoDeJogador || NeoTuffle || tuffle_bp_roubado > 0 || !(segundos > 0) || !double.IsFinite(segundos)) return;
		atividade417 = Math.Round(atividade417 + segundos, 6);
		preparo417 = Math.Min(TempoDePreparo417, Math.Round(preparo417 + segundos, 6));
	}

	public double EspacoDeBp417(double pedido) =>
		Math.Max(0, LimitarAoTempoDeTreino(pedido));

	public string? RecusaDaAgua417()
	{
		if (agua417) return "A Água Ultra Divina já fortaleceu este personagem.";
		if (bpConquistado417 < 500) return "Conquiste 500 de BP em treino para enfrentar a prova da Água Ultra Divina.";
		if (EspacoDeBp417(150) < 150) return "Espere o limite de treino liberar espaço para os 150 de BP da Água Ultra Divina.";
		return null;
	}

	public bool ReceberAgua417()
	{
		if (RecusaDaAgua417() != null) return false;
		agua417 = true;
		golesDaAgua++;
		BP += 150;
		return true;
	}

	public string? RecusaDoGuru417()
	{
		if (guru417) return "O Grande Patriarca já fortaleceu este personagem.";
		return bpConquistado417 < 15_000 ? "Conquiste 15 mil de BP em treino para receber a bênção do Grande Patriarca." : null;
	}

	public bool ReceberGuru417()
	{
		if (RecusaDoGuru417() != null) return false;
		guru417 = true;
		return true;
	}
}
