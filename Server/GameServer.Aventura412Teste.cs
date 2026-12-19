using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Atlas = Jandirus.Core.World.AtlasDeAventura412;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	private void TesteAventura412(Action<bool, string> ok)
	{
		// (2026-12-16, o pedido 412) Usa as quinze plantas da partida e percorre as celulas sem teleporte nem voo.
		bool mapa = true;
		for (int i = 0; i < 15; i++)
		{
			var a = Atlas.De(i, 27);
			var b = Atlas.De(i, 28);
			var plano = Atlas.Planta(a).Colisao;
			mapa &= Atlas.Eh(a) && a.Hash != b.Hash && plano.BloqueadaNoArquivo(0, 0) && plano.Indestrutivel(0, 0);
			var fila = new Queue<(int X, int Y)>();
			var passou = new HashSet<(int X, int Y)>();
			fila.Enqueue((24, 42));
			while (fila.TryDequeue(out var pos))
			{
				(int x, int y) = pos;
				if (x < 0 || y < 0 || x >= Atlas.Lado || y >= Atlas.Lado || plano.BloqueadaNoArquivo(x, y) || !passou.Add(pos)) continue;
				fila.Enqueue((x + 1, y)); fila.Enqueue((x - 1, y)); fila.Enqueue((x, y + 1)); fila.Enqueue((x, y - 1));
			}
			mapa &= passou.Contains((7, 25)) && passou.Contains((41, 25)) && passou.Contains((24, 9)) && passou.Contains((8, 7));
		}
		ok(mapa, "aventura A1 paredes duras e objetivos acessiveis nos quinze mapas");
		ok(FichaDoChao(Atlas.De(5, 1)).Gravidade == 30 && FichaDoChao(Atlas.De(4, 1)).Gravidade == 1,
			"aventura A2 somente a caverna aplica gravidade 30x");
		var g = new Grupo412 { Raid = true, Membros = ["ana"], Tema = 6, Forca = 8000 };
		bool solo = EquipeValida412(g);
		g.Membros.Add("bia");
		ok(!solo && EquipeValida412(g), "aventura A3 raid exige dois integrantes");
		Selar412(g, "ana", true, 100000);
		Selar412(g, "ana", false, 101000);
		bool mesmo = g.Direita.Length > 0;
		Selar412(g, "bia", false, 111000);
		bool atrasada = g.Esquerda.Length > 0;
		Selar412(g, "ana", true, 112000);
		ok(!mesmo && !atrasada && g.Esquerda == "ana" && g.Direita == "bia", "aventura A4 selos exigem pessoas distintas na janela da raid");
		var molde = new MoldeDeNpc();
		var chefe = InimigoDaSala412(g, molde, true, false);
		g.Raid = false;
		var facil = InimigoDaSala412(g, molde, true, false);
		ok(chefe.EhChefe && !molde.EhChefe && chefe.Estagios.Length == 2 && chefe.Estagios[1].Forma == "ssj1"
			&& chefe.Estagios[0].Bp > facil.Estagios[0].Bp, "aventura A5 o chefe da raid transforma e supera o da dungeon sem mudar a matriz");

		var e = Enigmas412[0];
		bool bom = Decifrado412(g, Atlas.Altar, "10", e);
		bool remoto = Decifrado412(g, Atlas.Entrada, "10", e);
		bool errado = Decifrado412(g, Atlas.Altar, "11", e);
		g.Esquerda = "";
		ok(bom && !remoto && !errado && !Decifrado412(g, Atlas.Altar, "10", e), "aventura A6 duas pistas e resposta certa junto ao altar");
		ok(SinalAberto412(6, 299999) && !SinalAberto412(6, 300000) && SinalAberto412(6, 900000)
			&& PosicaoDoSinal412(0, 0).X != PosicaoDoSinal412(0, 60000).X, "aventura A7 nave a deriva e janela do portal");
		ok(!Publica412(Espaco.ZonaDe(Sistemas.Vampa)) && !Publica412(ZoneKey.Procedural(Yardrat.Nome, 7))
			&& !Publica412(ZoneKey.Premade("Earth")) && Publica412(ZoneKey.Procedural("Deserto-120", 2)),
			"aventura A8 mapas secretos e predefinidos nao entram no mercado");
		var v = new Viajante412();
		var oferta = new OfertaDeCarta412(1, 2, "#21", 500, 60000);
		bool compra = PodeComprarCarta412("ana", "bia", v, oferta, 50000) && !PodeComprarCarta412("ana", "ana", v, oferta, 50000);
		v.Cartas.Add("#21");
		ok(compra && !PodeComprarCarta412("ana", "bia", v, oferta, 50000), "aventura A9 a mesma rota nao e cobrada de novo");
		var c = new Caminho412 { Parte = 1 };
		var h = Historias412["Android"];
		ok(Escolha412(c, "rota.b") && !Escolha412(c, "rota.a") && c.Alternativa && ProvaDaHistoria412(c, h) == Tarefa412.Mente,
			"aventura A10 a escolha trava a rota e muda a prova");
		ok(Historias412.Count == 25 && Historias412.Values.All(h => h.A.Final != h.B.Final && h.A.Tarefa != h.B.Tarefa)
			&& HistoriaDe412("Tsujin", true) == "NeoTuffle" && HistoriaDe412("Halfbreed", false) == "Halfbreed"
			&& HistoriaDe412("MundoDistante", false) == "Procedural", "aventura A11 campanhas com duas rotas e finais proprios");
		v.Campanhas["Android"] = new Caminho412 { Parte = 2, Alternativa = true };
		string salvo = System.Text.Json.JsonSerializer.Serialize(v, Opcoes412);
		var lido = System.Text.Json.JsonSerializer.Deserialize<Viajante412>(salvo, Opcoes412);
		ok(lido?.Campanhas["Android"].Alternativa == true && lido.Cartas.Contains("#21"), "aventura A12 campanha e carta atravessam o save");
	}
}
