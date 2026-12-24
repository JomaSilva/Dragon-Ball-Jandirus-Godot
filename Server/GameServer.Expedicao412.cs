using Jandirus.Core.World;
using Atlas = Jandirus.Core.World.AtlasDeAventura412;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) Cada vestigio fica num ponto do espaco real. A mesma efemeride localiza e confere a chegada.
	private sealed record Enigma412(Vec2 Pos, string Oeste, string Leste, string Prova, int Resposta, string Reliquia);
	private static readonly Enigma412[] Enigmas412 =
	[
		new(new(16500, 15800), "A nave perdeu três dos oito motores.", "Cada motor ativo pede duas células.",
			"Quantas células ligam os motores restantes?", 10, "Diário da capitã"),
		new(new(-18300, -16600), "A cultura dobra a cada hora.", "A amostra inicial tinha três células.",
			"Quantas células há após três horas?", 24, "Ampola criogênica"),
		new(new(-18300, 17100), "A cidade tinha cinco bairros de sete torres.", "Três torres viraram pó.",
			"Quantas torres sobreviveram?", 32, "Mapa da cidade perdida"),
		new(new(18900, -15900), "Os sinos tocam a cada três minutos.", "O gongo toca a cada quatro minutos.",
			"Tocaram juntos agora. Daqui a quantos minutos voltam a coincidir?", 12, "Sino de jade"),
		new(new(24800, 0), "A prisão tem quatro alas de nove celas.", "Seis celas estão vazias.",
			"Quantas celas estão ocupadas?", 30, "Chave do último carcereiro"),
		new(new(-25800, 0), "O ninho tem onze filhotes.", "Cada filhote deixa duas pegadas por salto.",
			"Quantas pegadas ficam após todos saltarem duas vezes?", 44, "Ovo de âmbar"),
		new(new(0, 22700), "No espelho, o último algarismo vira o primeiro.", "O arco exibe o número 317.",
			"Que número aparece com os algarismos em ordem inversa?", 713, "Caco dimensional"),
		new(new(0, -23600), "O núcleo alterna pulsos de dois e cinco segundos.", "O ciclo tem quatro pares de pulsos.",
			"Quantos segundos dura um ciclo completo?", 28, "Memória de cristal"),
	];

	private static Vec2 PosicaoDoSinal412(int indice, long agora) => indice != 0 ? Enigmas412[indice].Pos :
		Enigmas412[indice].Pos + new Vec2((float)Math.Sin(agora / 60000d) * 480, (float)Math.Cos(agora / 60000d) * 480);
	private static bool SinalAberto412(int indice, long agora) => indice != 6 || agora % 900000 < 300000;

	private void Expedicoes412(ServerPlayer p, Viajante412 v, string acao, Tela412 t)
	{
		long agora = NowMs();
		t.Linha("Siga os sinais no espaço. Aproxime-se a até 320 px e reabra esta aba.");
		t.Linha("Ao entrar, sua cápsula fica atracada no espaço até você voltar. A viagem interna dura até dez minutos.");
		t.Linha($"Relíquias recuperadas • {v.Reliquias.Count} de {Enigmas412.Length}");
		bool espaco = Espaco.EhEspaco(p.Zone);
		if (espaco) t.Linha($"Sua posição • X {p.Pos.X:0} • Y {p.Pos.Y:0}");
		for (int i = 0; i < Enigmas412.Length; i++)
		{
			int tema = i + Atlas.Expedicoes;
			string nome = Atlas.Nome(tema);
			Vec2 pos = PosicaoDoSinal412(i, agora);
			t.Linha($"{nome} • X {pos.X:0} • Y {pos.Y:0}");
			if (v.Reliquias.Contains(tema)) { t.Linha(Enigmas412[i].Reliquia); continue; }
			if (!SinalAberto412(i, agora))
			{
				t.Linha($"O portal reabre em {(900000 - agora % 900000 + 999) / 1000} s.");
				continue;
			}
			if (!espaco) continue;
			t.Marca(pos, nome);
			t.Linha(RumoDe(p.Pos, pos));
			if (Vec2.Distance(p.Pos, pos) > 320) continue;
			string entrar = $"sinal.{i}";
			if (acao == entrar)
			{
				if (!PodePartir412(p, true)) { t.Linha("Termine o combate e solte o que estiver segurando."); return; }
				var g = NovoGrupo412(p, tema, false);
				g.Fase = 1;
				g.Prazo = agora + 600000;
				EntrarNaAventura412(p, g);
				if (_m412.Aventuras.Descobridores.TryAdd(tema, p.Name))
					Anunciar412($"{p.NomeVisto} foi a primeira pessoa a explorar {nome}.");
				MenuGrupo412(p, g, "", "", t);
				return;
			}
			t.Botao(entrar, "Entrar no local");
		}
		t.Botao("atualizar", "Atualizar sinais");
	}

	private static bool Decifrado412(Grupo412 g, Vec2 pos, string texto, Enigma412 enigma) =>
		g.Esquerda.Length > 0 && g.Direita.Length > 0 && PertoDoSelo412(pos, Atlas.Altar)
		&& int.TryParse(texto, out int n) && n == enigma.Resposta;

	private void MenuEnigma412(ServerPlayer p, Grupo412 g, string acao, string texto, Tela412 t)
	{
		Enigma412 e = Enigmas412[g.Tema - Atlas.Expedicoes];
		t.Linha("Investigue as alas oeste e leste. Depois leve as duas pistas ao altar ao norte.");
		bool Pergaminho(string lado, Vec2 ponto, string rotulo, string pista, string quem)
		{
			if (acao == lado && PertoDoSelo412(p.Pos, ponto)) quem = p.Assinatura;
			if (quem.Length > 0) { t.Linha(pista); return true; }
			t.Botao(lado, rotulo);
			t.Marca(ponto, rotulo);
			t.Linha(RumoDe(p.Pos, ponto));
			return false;
		}
		if (Pergaminho("oeste", Atlas.Oeste, "Ler inscrição oeste", e.Oeste, g.Esquerda)) g.Esquerda = p.Assinatura;
		if (Pergaminho("leste", Atlas.Leste, "Ler inscrição leste", e.Leste, g.Direita)) g.Direita = p.Assinatura;
		if (g.Esquerda.Length == 0 || g.Direita.Length == 0) return;
		t.Marca(Atlas.Altar, "Altar do enigma");
		t.Linha(e.Prova);
		t.Linha(RumoDe(p.Pos, Atlas.Altar));
		if (acao == "resolver" && Decifrado412(g, p.Pos, texto, e))
		{
			g.Concluido = true;
			g.Prazo = NowMs() + 45000;
			if (ViajanteDe412(p).Reliquias.Add(g.Tema))
			{
				DarRecursos(p, 500);
				Premiar412(p, "expedicao");
				SalvarMundo412();
				Persistir(p);
				t.Linha($"Você recuperou {e.Reliquia} e 500 recursos.");
			}
			return;
		}
		if (acao == "resolver") t.Linha("Chegue ao altar e confira o número nas duas pistas.");
		t.Botao("resolver", "Responder no altar", "Digite apenas o número");
	}
}
