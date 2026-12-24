using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Atlas = Jandirus.Core.World.AtlasDeAventura412;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	private sealed class Grupo412
	{
		public ulong Id;
		public string Lider = "";
		public ZoneKey Partida;
		public Vec2 Reuniao;
		public int Tema, Fase, Chefe;
		public bool Raid, Secundario, Clonou, Concluido;
		public string Esquerda = "", Direita = "";
		public long Prazo, Pulso, SeloAte;
		public double Forca;
		public HashSet<string> Membros = [], Autores = [];
		public HashSet<int> Criados = [], Pendentes = [];
		public bool Expedicao => Tema >= Atlas.Expedicoes;
		public ZoneKey Zona => Atlas.De(Tema, Id);
	}

	private readonly Dictionary<ulong, Grupo412> _grupos412 = [];
	private static readonly (string Raca, string Nome, string Perigo, string Extra)[] Chefes412 =
	[
		("Android", "Íon 08", "O androide absorve Ki de quem fica perto dele.", "Desconectar a bateria auxiliar"),
		("Frost Demon", "Soberano Brumal", "O soberano chama sua guarda quando perde força.", "Libertar os prisioneiros do império"),
		("Meta", "Núcleo Atria", "O núcleo fabrica cópias de combate.", "Resgatar a tripulação da nave"),
		("Demon", "Abade Cinzento", "O abade recupera vida enquanto o pacto durar.", "Quebrar o pacto de cura"),
		("SpiritDoll", "Eco de Vidro", "Dois reflexos defendem a segunda forma do Eco.", "Recuperar a lembrança perdida"),
		("BioAndroid", "Basalto", "Gravidade de 30x. Basalto regenera os membros feridos.", "Desligar o segundo regenerador"),
		("Saiyan", "Kabu", "O campeão vira Super Saiyajin quando um membro chega à metade.", "Salvar os lutadores da arquibancada"),
	];

	private Grupo412? GrupoDe412(ServerPlayer p) =>
		_grupos412.Values.FirstOrDefault(g => g.Membros.Contains(p.Assinatura) && (g.Fase == 0 || g.Zona.Equals(p.Zone)));

	private static bool EquipeValida412(Grupo412 g) => g.Membros.Count >= (g.Raid ? 2 : 1) && g.Membros.Count <= (g.Raid ? 6 : 3);
	private static bool PertoDoSelo412(Vec2 pos, Vec2 alvo) => Vec2.Distance(pos, alvo) <= ZoneCollision.TileSize * 2.4f;

	private bool NaReuniao412(ServerPlayer p, Grupo412 g) =>
		p.Zone.Equals(g.Partida) && Vec2.Distance(p.Pos, g.Reuniao) <= 8 * ZoneCollision.TileSize && PodePartir412(p, false);

	private Grupo412 NovoGrupo412(ServerPlayer p, int tema, bool raid)
	{
		var g = new Grupo412
		{
			Id = ++_m412.Aventuras.Sequencia, Lider = p.Assinatura, Reuniao = p.Pos, Partida = p.Zone,
			Tema = tema, Raid = raid, Prazo = NowMs() + 180000, Membros = [p.Assinatura],
		};
		_grupos412.Add(g.Id, g);
		return g;
	}

	private void Incursao412(ServerPlayer p, string acao, Tela412 t)
	{
		if (!PodePartir412(p, false))
		{
			t.Linha("Reúna o grupo na superfície, fora de combate, sem pilotar, agarrar ou carregar esferas.");
			return;
		}
		t.Linha("Dungeon para 1 a 3 ou raid para 2 a 6. A raid exige duas pessoas nos selos em até 10 s.");
		t.Linha("Reúna todos a até oito passos de quem abriu a sala. Cada pessoa entra pelo próprio menu.");
		long agora = NowMs();
		var v = ViajanteDe412(p);
		foreach (var g in _grupos412.Values.Where(x => x.Fase == 0 && x.Prazo > agora && NaReuniao412(p, x)))
		{
			var lider = Jogadores.FirstOrDefault(x => x.Assinatura == g.Lider);
			if (lider == null || g.Membros.Count >= (g.Raid ? 6 : 3) || v.Regresso.GetValueOrDefault(g.Tema) > agora) continue;
			string entrar = $"entrar.{g.Id}";
			if (acao == entrar)
			{
				g.Membros.Add(p.Assinatura);
				MenuGrupo412(p, g, "", "", t);
				return;
			}
			t.Botao(entrar, $"Entrar com {lider.NomeVisto} • {Atlas.Nome(g.Tema)} • {(g.Raid ? "Raid" : "Dungeon")}");
		}

		for (int i = 0; i < Atlas.Expedicoes; i++)
		{
			string d = $"d.{i}", r = $"r.{i}";
			if (v.Regresso.GetValueOrDefault(i) > agora)
			{
				t.Linha($"{Atlas.Nome(i)} reabre em {(v.Regresso[i] - agora + 999) / 1000} s.");
				continue;
			}
			if (acao == d || acao == r)
			{
				MenuGrupo412(p, NovoGrupo412(p, i, acao == r), "", "", t);
				return;
			}
			t.Linha(Atlas.Nome(i));
			t.Linha(Chefes412[i].Perigo);
			t.Botao(d, "Abrir dungeon");
			t.Botao(r, "Abrir raid difícil");
		}
	}

	private void MenuGrupo412(ServerPlayer p, Grupo412 g, string acao, string texto, Tela412 t)
	{
		long agora = NowMs();
		string sig = p.Assinatura;
		if (acao == "sair")
		{
			g.Membros.Remove(sig);
			if (g.Fase != 0) VoltarDaAventura412(p);
			if (g.Membros.Count == 0 || (g.Fase == 0 && g.Lider == sig)) Fechar412(g, "A sala foi encerrada.");
			t.Linha("Você saiu do grupo.");
			return;
		}
		t.Linha(Atlas.Nome(g.Tema));
		t.Linha($"Tempo restante de {(int)Math.Max(0, (g.Prazo - agora) / 1000)} s.");
		if (g.Prazo <= agora) return;
		if (g.Fase == 0)
		{
			var pessoas = Jogadores.Where(x => g.Membros.Contains(x.Assinatura)).ToArray();
			bool pronto = EquipeValida412(g) && pessoas.Length == g.Membros.Count && pessoas.All(x => NaReuniao412(x, g));
			if (sig == g.Lider && pronto && acao == "partir")
			{
				g.Fase = 1;
				g.Prazo = agora + (g.Raid ? 600000 : 900000);
				g.Forca = Math.Max(10, pessoas.Max(x => x.Ficha.BP));
				foreach (var pessoa in pessoas) EntrarNaAventura412(pessoa, g);
				Guarda412(g, Atlas.Oeste, false);
				Guarda412(g, Atlas.Leste, false);
				if (g.Raid) Guarda412(g, Atlas.Centro, false);
				if (g.Pendentes.Count < 2) { Fechar412(g, "O grupo retornou sem encontrar os guardas."); return; }
				AvisarGrupo412(g, "Derrubem os guardas e ativem os dois selos. O objetivo extra fica a noroeste.");
			}
			else
			{
				t.Linha(g.Raid ? "Raid difícil • 2 a 6 pessoas • 10 minutos" : "Dungeon • 1 a 3 pessoas • 15 minutos");
				foreach (var x in pessoas) t.Linha($"Integrante • {x.NomeVisto}");
				if (pronto && sig == g.Lider) t.Botao("partir", "Levar o grupo à entrada");
				else t.Linha("Aguardando o líder e os integrantes perto do ponto de reunião.");
				t.Marca(g.Reuniao, "Ponto de reunião");
				t.Botao("sair", "Sair do grupo");
				return;
			}
		}

		t.Botao("sair", "Voltar ao ponto de partida");
		if (g.Concluido) { t.Linha("Objetivo concluído. A saída está aberta."); return; }
		if (g.Expedicao) { MenuEnigma412(p, g, acao, texto, t); return; }

		var chefe = Chefes412[g.Tema];
		t.Linha(chefe.Perigo);
		if (!g.Secundario)
		{
			t.Marca(Atlas.Segredo, chefe.Extra);
			if (acao == "extra" && PertoDoSelo412(p.Pos, Atlas.Segredo)) { g.Secundario = true; g.Autores.Add(sig); }
			else t.Botao("extra", chefe.Extra);
		}
		if (g.Secundario) t.Linha("Objetivo extra cumprido. Cada integrante ativo ganha mais 300 recursos.");
		if (g.Fase == 1)
		{
			t.Marca(Atlas.Oeste, "Selo oeste");
			t.Marca(Atlas.Leste, "Selo leste");
			if (g.Pendentes.Count == 0)
			{
				if (acao == "oeste" && PertoDoSelo412(p.Pos, Atlas.Oeste)) Selar412(g, sig, true, agora);
				if (acao == "leste" && PertoDoSelo412(p.Pos, Atlas.Leste)) Selar412(g, sig, false, agora);
				if (g.Esquerda.Length == 0) t.Botao("oeste", "Ativar o selo oeste");
				if (g.Direita.Length == 0) t.Botao("leste", "Ativar o selo leste");
				if (g.Raid) t.Linha("Cada pessoa deve tocar um selo diferente com até 10 segundos de intervalo.");
			}
		}
		t.Linha($"Oponentes restantes • {g.Pendentes.Count}");
		foreach (int id in g.Pendentes)
			if (_players.TryGetValue(id, out var alvo)) t.Marca(alvo.Pos, alvo.Name);
		t.Botao("atualizar", "Atualizar objetivos");
	}

	private static void Selar412(Grupo412 g, string quem, bool oeste, long agora)
	{
		if (g.Raid && agora > g.SeloAte) g.Esquerda = g.Direita = "";
		if (g.Raid && (oeste ? g.Direita : g.Esquerda) == quem) return;
		if (g.Esquerda.Length == 0 && g.Direita.Length == 0) g.SeloAte = agora + 10000;
		if (oeste) g.Esquerda = quem;
		else g.Direita = quem;
		g.Autores.Add(quem);
	}

	private static MoldeDeNpc InimigoDaSala412(Grupo412 g, MoldeDeNpc baseNpc, bool chefe, bool copia)
	{
		MoldeDeNpc m = baseNpc.Copiar();
		var ficha = Chefes412[g.Tema];
		m.Id = $"incursao_{g.Tema}_{(chefe ? 1 : 0)}";
		m.NomesPorRaca = [];
		m.Nome = chefe ? ficha.Nome : copia ? "Reflexo hostil" : "Sentinela";
		m.Nomes = [m.Nome];
		m.Racas = [ficha.Raca];
		m.AscendePorDecisao = false;
		m.BpRelativo = 0;
		m.BpMin = m.BpMax = g.Forca * (g.Raid ? 0.75 : 0.42);
		if (!chefe) return m;
		double bp = g.Forca * (g.Raid ? 1.45 : 0.80);
		bool ssj = ficha.Raca == "Saiyan";
		m.Tipo = TipoDeNpc.Chefe;
		m.Formas = ssj ? ["ssj1"] : [];
		m.Roupa = ["Armor_Elite", "Clothes, Saiyan Shoes"];
		m.Estagios =
		[
			new() { Nome = "Vigília", Bp = bp, GatilhoMembro = 0.5, Cura = g.Raid ? 0.55 : 0.25 },
			new() { Nome = "Sobrecarga", Bp = bp * (ssj ? 1.05 : 1.4), Forma = ssj ? "ssj1" : "", Anuncio = "A segunda forma rompeu o selo!" },
		];
		return m;
	}

	private int Guarda412(Grupo412 g, Vec2 ponto, bool chefe, bool copia = false)
	{
		if (_moldes?.Get("vilao_avulso") is not { } modelo) return 0;
		MoldeDeNpc m = InimigoDaSala412(g, modelo, chefe, copia);
		var npc = NascerNpc(m.Id, g.Zona, ponto, g.Id * 64 + (ulong)g.Criados.Count, moldeDaSala: m);
		if (npc?.Papel == null) return 0;
		npc.Papel.DaSaga = true;
		npc.Ficha.KiDeChefe = chefe;
		EnsinarOVooAoNpc(npc);
		g.Criados.Add(npc.Id);
		g.Pendentes.Add(npc.Id);
		return npc.Id;
	}

	private void PulsoDoGrupo412(Grupo412 g, long agora)
	{
		if (agora >= g.Prazo) { Fechar412(g, "A passagem se fechou."); return; }
		var grupo = Jogadores.Where(p => g.Membros.Contains(p.Assinatura) && (g.Fase == 0 || p.Zone.Equals(g.Zona)) && !p.Ficha.dead).ToArray();
		if (grupo.Length == 0 || (g.Fase == 0 && !grupo.Any(p => p.Assinatura == g.Lider)))
		{ Fechar412(g, "O grupo se desfez."); return; }
		if (g.Fase == 0 || g.Concluido) return;
		if (g.Expedicao)
		{
			foreach (var p in grupo.Where(p => !p.Deitado && p.Moving)) Credito412(p, 50);
			return;
		}
		foreach (var p in grupo)
		{
			if (!p.Deitado && p.Combate.EmBrigaComAlguem && AgiuEmCombate412(p))
			{
				g.Autores.Add(p.Assinatura);
				Credito412(p, g.Raid ? 95 : 85);
			}
		}
		if (g.Pendentes.Any(id => !_players.ContainsKey(id))) { Fechar412(g, "A luta terminou sem um vencedor do grupo."); return; }
		if (g.Fase == 1)
		{
			if (g.Pendentes.Count != 0) return;
			if (g.Raid && agora > g.SeloAte && (g.Esquerda.Length == 0 || g.Direita.Length == 0)) g.Esquerda = g.Direita = "";
			if (g.Esquerda.Length == 0 || g.Direita.Length == 0) return;
			RetirarGuardas412(g);
			g.Fase = 2;
			g.Chefe = Guarda412(g, Atlas.Altar, true);
			if (g.Chefe == 0) { Fechar412(g, "A passagem se fechou."); return; }
			AvisarGrupo412(g, "Os selos cederam. Enfrentem o chefe no altar ao norte!");
			return;
		}
		if (g.Pendentes.Count == 0)
		{
			g.Concluido = true;
			g.Prazo = agora + 45000;
			RetirarGuardas412(g);
			foreach (var p in grupo.Where(p => g.Autores.Contains(p.Assinatura)))
			{
				var v = ViajanteDe412(p);
				v.Regresso[g.Tema] = agora + 900000;
				DarRecursos(p, (g.Raid ? 900 : 300) + (g.Secundario ? 300 : 0));
				Premiar412(p, "raid");
				Persistir(p);
			}
			AvisarGrupo412(g, "Vitória! O grupo volta ao ponto de partida em 45 segundos.");
			SalvarMundo412();
			return;
		}
		if (!g.Pendentes.Contains(g.Chefe) || !_players.TryGetValue(g.Chefe, out var chefe) || chefe.Papel == null) return;
		if (!g.Clonou && g.Tema is 1 or 2 or 4 && chefe.Papel.Estagio > 0)
		{
			g.Clonou = true;
			Guarda412(g, Atlas.Oeste, false, g.Tema != 1);
			if (g.Raid || g.Tema == 4) Guarda412(g, Atlas.Leste, false, g.Tema != 1);
			AvisarGrupo412(g, "Reforços nos flancos! Derrotem todos para fechar a sala.");
		}
		if (agora < g.Pulso) return;
		g.Pulso = agora + 5000;
		if (g.Tema == 0)
		{
			foreach (var p in grupo.Where(p => Vec2.Distance(p.Pos, chefe.Pos) <= 5 * ZoneCollision.TileSize))
			{
				double drenado = Math.Min(p.Ficha.Ki, 0.08 * p.Ficha.MaxKi);
				if (drenado <= 0) continue;
				p.Ficha.Ki -= drenado;
				chefe.Combate.Corpo.Curar(1.5);
				Avisar(p, "O chefe absorveu parte do seu Ki. Afaste-se cinco passos.");
			}
		}
		if (g.Tema == 5 || g.Tema == 3 && !g.Secundario) chefe.Combate.Corpo.Curar(g.Secundario ? 1 : 3);
		chefe.Combate.SincronizarVida();
	}

	private void AvisarGrupo412(Grupo412 g, string recado)
	{
		foreach (var p in Jogadores.Where(p => g.Membros.Contains(p.Assinatura))) Avisar(p, recado);
	}

	private void RetirarGuardas412(Grupo412 g)
	{
		foreach (int id in g.Criados)
			if (_players.TryGetValue(id, out var npc) && EhNpcDoMundo(npc)) RemoverNpc(npc);
		g.Criados.Clear();
		g.Pendentes.Clear();
	}

	private void Fechar412(Grupo412 g, string aviso)
	{
		_grupos412.Remove(g.Id);
		RetirarGuardas412(g);
		AvisarGrupo412(g, aviso);
		foreach (var p in Jogadores.Where(p => p.Zone.Equals(g.Zona)).ToList()) VoltarDaAventura412(p);
	}
}
