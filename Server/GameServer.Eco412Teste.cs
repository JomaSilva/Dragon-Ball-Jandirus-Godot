using Jandirus.Core.Forms;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) O personagem que desperta a energia pode nao ser o de maior BP. O teste preserva essa diferenca.
	private void TesteEco412(Action<bool, string> ok)
	{
		var offline = new CharacterSave
		{
			Nome = "Lua", Raca = "Halfbreed",
			Ficha = new Fighter { BP = 900, Class = "Future Lineage", Zeni = 123 },
			Skills = ["privada412"], FormasDespertadas = [Catalogo.Rede("ssj1")],
		};
		var outro = new CharacterSave { Nome = "Sol", Raca = "Human", Ficha = new Fighter { BP = 200, expressedBP = 80000 } };
		ok(MaiorEco412([offline, outro]) == null, "eco E1 sem despertar divino nao ha reflexo");
		outro.Ficha.godki = new GodKiState { awakened = true };
		var e = MaiorEco412([outro, offline]);
		ok(e is { Nome: "Lua", Raca: "Halfbreed", BP: 900, Classe: "Future Lineage" }, "eco E2 o maior BP base independe de quem despertou");
		offline.Ficha.godki = new GodKiState { awakened = true };
		e = MaiorEco412([offline]);
		offline.Visual.Corpo = 7;
		offline.FormasDespertadas.Clear();
		var salvo = System.Text.Json.JsonSerializer.Serialize(e, Opcoes412);
		ok(e != null && e.Visual.Corpo != 7 && e.Liberadas.Contains(Catalogo.Rede("ssj1")) &&
			!salvo.Contains("privada412") && !salvo.Contains("Zeni"), "eco E3 aparencia independente sem saldo e sem tecnicas");
		double Mult(string id) => id == "rose" ? 32 : 2;
		int[] redes = [Catalogo.Rede("ssj1")];
		ok(FasesEco412("Halfbreed", redes, Mult).LastOrDefault() == "rose" && FasesEco412("Saiyan", [], Mult).LastOrDefault() == "rose",
			"eco E4 o Rose do eco vale para meio e puro");
		ok(FasesEco412("Human", [], Mult).Length == 0 &&
			FasesEco412("Heran", [Catalogo.Rede("heran1")], Mult).SequenceEqual(["heran1"]), "eco E5 outras racas nao ganham Rose");
		var d = new DueloEco412 { Formas = ["ssj1", "rose"], Inicio = 10000 };
		int cedo = ProximaDoEco412(d, 100, 21999);
		int noPrazo = ProximaDoEco412(d, 100, 22000);
		d.Fase = 1;
		ok(cedo == -1 && noPrazo == 0 && ProximaDoEco412(d, 60, 12000) == 1, "eco E6 forma por tempo ou dano");
		int[] muitas = [Catalogo.Rede("ssj3"), Catalogo.Rede("ssj1"), Catalogo.Rede("grade2"), Catalogo.Rede("ssj2"),
			Catalogo.Rede("ssj4"), Catalogo.Rede("blue_evolution")];
		double Forca(string id) => id == "blue_evolution" ? 56 : Mult(id);
		var longa = new DueloEco412 { Formas = FasesEco412("Saiyan", muitas, Forca), Inicio = 10000 };
		int salto = ProximaDoEco412(longa, 35, 10001);
		longa.Fase = salto + 1;
		ok(longa.Formas.Length == 7 && salto == 5 && longa.Formas[salto] == "rose" && ProximaDoEco412(longa, 100, 46000) == 6,
			"eco E7 escada completa salta sem perder o Rose");
		var corpo = new ServerPlayer { Papel = new PapelDeNpc(new MoldeDeNpc { Tipo = TipoDeNpc.Vilao }, 1) };
		CacarComEco412(corpo);
		ok(CacaOPlaneta(corpo) && !corpo.Papel.Pacifico && !_cercosDosViloes.TryGetValue(corpo, out _), "eco E8 caca jogadores sem cerco");
		var copia = new ModeloEco412 { BP = 900, Classe = "Future Lineage", Raca = "Halfbreed" };
		var fonte = new MoldeDeNpc { BpMax = 7 };
		var molde = MoldeDoEco412(copia, fonte);
		ok(molde.BpMin == 1800 && molde.BpMax == 1800 && MoldeDoEco412(copia, fonte).BpMax == 1800 && copia.BP == 900 && fonte.BpMax == 7,
			"eco E9 o corpo dobra uma vez o BP base mesmo no retorno");
	}
}
