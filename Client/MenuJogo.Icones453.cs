using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Skills;
using Raciais453 = Jandirus.Core.Races.Passivas;

namespace Jandirus.Client;

// (2026-12-19, o pedido 453) A mesma amostra da mesa de tecnicas. Cada miniatura precisa do seu
// proprio material, pois comprimento e escala variam entre a lista, o detalhe, as cartas e a barra.
public partial class MenuJogo
{
	private static Color CorDoGolpe453(GameClient c) => World.Instancia?.CorDoKiDe(c.LocalId) ?? Aura.CorDoKiCru;

	private static bool KameDoLimite453(GameClient c) =>
		Raciais453.DegrauSsj4(Jandirus.Core.Forms.Catalogo.PorRede(c.Atributos.FormaAtual)?.Id ?? "") > 0;

	private static string AssinaturaDoKi453(GameClient c) =>
		$"{c.ArteDoKamehameha}|{CorDoGolpe453(c).ToHtml()}|{c.Atributos.Classe}|{KameDoLimite453(c)}|"
		+ string.Join(',', c.Customizadas.Select(t => $"{t.Id}:{t.Arte}:{t.Tipo}:{t.Criada}"));

	private static AmostraDeKi? EfeitoDoGolpe453(string chave)
	{
		if (GameClient.Instance is not { } c) return null;
		ArteDeKi arte;
		TipoDeProjetil tipo;
		bool limite = false;
		if (chave.StartsWith("custom:"))
		{
			var t = c.Customizadas.FirstOrDefault(t => t.Criada && t.Verbo == chave[7..]);
			if (t == null) return null;
			tipo = t.Tipo;
			arte = t.Arte == ArteDeKi.Nenhuma ? ArteDeProjetil.PadraoDoCustom(tipo) : t.Arte;
		}
		else
		{
			string id = chave.StartsWith("hab:") ? chave[4..] : chave;
			if (id.Equals(Raciais453.VerboDoKamehameha, StringComparison.OrdinalIgnoreCase))
			{
				arte = c.ArteDoKamehameha;
				limite = KameDoLimite453(c);
			}
			else
			{
				arte = ArteDeProjetil.De(id, c.Atributos.Raca ?? "", c.Atributos.Classe ?? "", 0UL);
				// O cuspe usa a esfera neutra. Escudos, estilos e passivas conservam a arte propria.
				if (arte == ArteDeKi.Nenhuma && id != "Acid_Spit") return null;
			}
			tipo = ArteDeKiNoCliente.EFeixe(arte) ? TipoDeProjetil.Beam : TipoDeProjetil.Blast;
		}
		bool neutra = tipo != TipoDeProjetil.Beam && ArteDeKiNoCliente.EstiloDaBola(arte).SemTinta;
		return new AmostraDeKi { Tipo = tipo, Arte = arte, Cor = neutra ? Colors.Black : CorDoGolpe453(c), DoLimite = limite };
	}

	private static TextureRect MiniDoGolpe453(AmostraDeKi amostra, int lado)
	{
		var icone = MiniTec453(null, lado);
		icone.AddChild(amostra);
		amostra.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		return icone;
	}

	private static TextureRect MiniDoVerbo453(Verbo v, int lado) => EfeitoDoGolpe453(v.Chave) is { } amostra
		? MiniDoGolpe453(amostra, lado) : MiniTec453(IlustracaoTec453(v), lado);

	private static TextureRect MiniDaSkill453(Skill s, int lado)
	{
		foreach (string verbo in s.Verbos)
			if (EfeitoDoGolpe453(verbo) is { } amostra) return MiniDoGolpe453(amostra, lado);
		return MiniTec453(ArteDaSkill(s), lado);
	}
}
