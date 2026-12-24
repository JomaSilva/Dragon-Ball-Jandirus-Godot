using Jandirus.Core.Combat;
using Jandirus.Core.Forms;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	private enum Modalidade412 { Parelha, Duplas, Trios, Quintetos, Sobrevivencia, Marcial, Racial, Discipulos, Planetas, Escolas }
	private static readonly string[] Copas412 =
	[
		"BP igualado", "Duplas 2x2", "Trios 3x3", "Equipes 5x5", "Sobrevivência", "Artes marciais", "Copa racial",
		"Copa de Discípulos", "Copa Interplanetária", "Copa dos Dojos"
	];

	private static int Tamanho412(Modalidade412 regra) => regra switch
	{
		Modalidade412.Duplas => 2,
		Modalidade412.Trios => 3,
		Modalidade412.Quintetos => 5,
		Modalidade412.Sobrevivencia => 0,
		_ => 1,
	};

	private sealed class Competidor412(ServerPlayer p, int lado, string escola)
	{
		public readonly ServerPlayer Corpo = p;
		public readonly int Lado = lado;
		public readonly string Escola = escola, Raca = p.Race;
		public readonly ZoneKey Zona = p.Zone;
		public Vec2 Origem;
		public bool Letal, Lutou, Fora, Desistiu;
	}

	private sealed class Liga412(Modalidade412 regra, long agora)
	{
		public readonly Modalidade412 Regra = regra;
		public readonly int Tamanho = Tamanho412(regra);
		public readonly List<Competidor412> Lista = [];
		public long Prazo = agora + 120_000;
		public bool EmCampo, Contagem;
		public TorneioVivo Palco = new();
		public string Nome => Copas412[(int)Regra];
		public Competidor412? Procurar(ServerPlayer p) => Lista.Find(x => x.Corpo == p && !x.Fora);
		public bool Completa => Lista.Count == (Tamanho == 0 ? 16 : Tamanho * 2);
	}

	// (2026-12-16, o pedido 412) O placar e do wipe. Inscricoes, lado, contagem e modificadores de combate nao vao ao disco.
	private Liga412? _liga412;
	private bool LigaEmCampo412 => _liga412?.EmCampo == true;
	private bool NaLiga412(ServerPlayer p) => LigaEmCampo412 && _liga412!.Procurar(p) != null;
	private bool Artes412(ServerPlayer p) => _liga412?.Regra == Modalidade412.Marcial && NaLiga412(p);
	private bool ContagemLiga412(ServerPlayer p) => _liga412?.Contagem == true && NaLiga412(p);

	private static bool BloquearAcao412(bool artes, Protocol.C2S id) => id switch
	{
		Protocol.C2S.Lethal or Protocol.C2S.Cargo or Protocol.C2S.Tech or Protocol.C2S.Activity or Protocol.C2S.Bloco => true,
		Protocol.C2S.Habilidade or Protocol.C2S.Carregar or Protocol.C2S.Zanzoken or Protocol.C2S.Transformar => artes,
		_ => false
	};

	private bool RecusaLiga412(ServerPlayer p, Protocol.C2S id) => NaLiga412(p) && BloquearAcao412(Artes412(p), id);

	private static bool TecnicaLiga412(string id) => id.Split(':', 2)[0] is
		"Basic_Blast" or "Ki_Wave" or "Guided_Ball" or "Kamehameha" or "Galick_Ho" or "Death_Beam" or "Dodon_Ray" or "Final_Flash"
		or "Masenko" or "voar" or "agarrar";

	private static bool SemPoderes412(ServerPlayer p) =>
		(p.Forma.NaBase || p.Forma.Atual == Catalogo.IdDoPiso(Perfil(p))) && p.Oozaru == FormaOozaru.Nao
		&& p.Disciplina == null && !p.Carregando && !p.Voando && p.Ficha.KaioPcnt <= 1;

	private bool BarrarNaLiga412(ServerPlayer alvo, CombatState atacante)
	{
		if (_liga412 is not { EmCampo: true } l) return false;
		Competidor412? d = l.Procurar(alvo);
		var a = l.Lista.Find(x => !x.Fora && ReferenceEquals(x.Corpo.Combate, atacante));
		if (d == null && a == null) return false;
		return l.Contagem || d == null || a == null || d.Lado == a.Lado;
	}

	private void TrocaLiga412(ServerPlayer a, ServerPlayer d)
	{
		if (!EhJogador(a) || MesmoIp(a, d)) return;
		MarcarGolpe412(a, d, NowMs());
		if (_liga412 is not { EmCampo: true, Contagem: false } l || l.Procurar(a) is not { } x || l.Procurar(d) is not { } y) return;
		if (x.Lado != y.Lado && AtacouHaPouco(d, a)) x.Lutou = y.Lutou = true;
	}

	// (2026-12-16, o pedido 412) Um representante por escola ou planeta. O vinculo e conferido tambem no instante do transporte.
	private bool Representa412(Competidor412 c, Modalidade412 regra)
	{
		if (regra is not (Modalidade412.Escolas or Modalidade412.Discipulos)) return true;
		string sig = c.Corpo.Assinatura;
		if (MinhaEscola412(sig, out var m) is not { } e || m == null || m.Escola != c.Escola) return false;
		if (regra == Modalidade412.Escolas) return true;
		if (m.Grau < 1 || m.Escola == sig) return false;
		return DoMundo412(m.Escola) || (e.Indicado == sig && MestreDe(sig) == m.Escola);
	}

	private bool ProntoLiga412(Competidor412 c, Modalidade412 regra)
	{
		var p = c.Corpo;
		if (!_players.TryGetValue(p.Id, out var aqui) || aqui != p || !EhJogador(p) || p.Ficha.dead || p.Deitado || p.Ficha.train || p.Ficha.med
			|| p.Zone.Hash != c.Zona.Hash || p.Race != c.Raca || p.Combate.Blindado || RecusaOComandoDeCorpo(p) || p.Combate.EmBrigaComAlguem
			|| FichaDeVerdade(p) != p.Ficha || FusaoDe(p.Id) != null || EstaPilotando(p.Id) || p.AgarradoPorId != 0 || p.AgarrandoId != 0
			|| p.Carregando || p.PersonagemConsumido || OcupadoPorFusao(p.Id) || _canais.ContainsKey(p.Id)
			|| p.Ficha.zoneMasteryMult > 1 || GrupoDe412(p) != null || !Representa412(c, regra)) return false;
		if (regra == Modalidade412.Marcial && (!SemPoderes412(p) || BuffsDe(p.Id).Count > 0 || _escudoAtivo.ContainsKey(p.Id))) return false;
		return regra == Modalidade412.Planetas ? Sedes412.Contains(p.Zone.Name) : p.Zone.Name == _torneioCfg.Terra.Zona;
	}

	private static bool VagaNaCopa412(Liga412 l, Competidor412 c)
	{
		if (l.Completa || l.Lista.Any(x => x.Corpo == c.Corpo || x.Corpo.Id == c.Corpo.Id
			|| (c.Corpo.Conta.Length > 0 && x.Corpo.Conta == c.Corpo.Conta))) return false;
		if (l.Tamanho == 0) return l.Lista.All(x => x.Lado != c.Lado);
		if (c.Lado is < 1 or > 2 || l.Lista.Count(x => x.Lado == c.Lado) >= l.Tamanho) return false;
		return l.Regra switch
		{
			Modalidade412.Racial => l.Lista.All(x => x.Raca == c.Raca),
			Modalidade412.Escolas or Modalidade412.Discipulos => c.Escola.Length != 0 && l.Lista.All(x => x.Escola != c.Escola),
			Modalidade412.Planetas => l.Lista.All(x => x.Zona.Hash != c.Zona.Hash),
			_ => true
		};
	}

	private void Candidatar412(ServerPlayer p, Liga412 l, int lado)
	{
		if (l.EmCampo || _torneio != null || ArenaComOCell) return;
		if (l.Tamanho == 0) lado = p.Id;
		var c = new Competidor412(p, lado, ArtesDoMundo412.Alunos.GetValueOrDefault(p.Assinatura)?.Escola ?? "");
		if (!ProntoLiga412(c, l.Regra))
		{
			Avisar(p, "Confira as regras da copa. Fique de pé, livre, sem treino ou combate no planeta de inscrição.");
			return;
		}
		if (l.Lista.Any(x => MesmoIp(p, x.Corpo))) { Avisar(p, FraseDoMesmoIp); return; }
		if (!VagaNaCopa412(l, c)) { Avisar(p, "O lado está cheio ou sua inscrição não atende à regra da copa."); return; }
		l.Lista.Add(c);
		if (_liga412 == null)
		{
			_liga412 = l;
			Anunciar412($"Inscrições abertas por dois minutos · {l.Nome}.");
		}
		Avisar(p, "Inscrição confirmada. Fique no planeta de inscrição até a chamada da liga.");
		if (l.Completa) IniciarLiga412(l);
	}

	private bool InscricaoValida412(Liga412 l)
	{
		if (_torneio != null || ArenaComOCell || l.Lista.Count == 0 || NowMs() > l.Prazo) return false;
		foreach (var c in l.Lista.Where(x => !ProntoLiga412(x, l.Regra)).ToList())
		{
			l.Lista.Remove(c);
			Avisar(c.Corpo, "A inscrição caiu. Você deixou de cumprir as condições da copa.");
		}
		return l.Lista.Count > 0;
	}

	private static Vec2 LugarLiga412(Liga412 l, int indice)
	{
		var c = l.Lista[indice];
		Vec2 meio = l.Palco.Arena.Centro;
		if (l.Tamanho > 0)
		{
			int ordem = l.Lista.Take(indice).Count(x => x.Lado == c.Lado);
			return meio + new Vec2(c.Lado == 1 ? -5 : 5, ordem * 3 - 1.5f * (l.Tamanho - 1)) * ZoneCollision.TileSize;
		}
		float angulo = 2 * MathF.PI * indice / l.Lista.Count;
		return meio + new Vec2(MathF.Cos(angulo), MathF.Sin(angulo)) * (9 * ZoneCollision.TileSize);
	}

	private void IniciarLiga412(Liga412 l)
	{
		if (l.EmCampo) return;
		if (!InscricaoValida412(l)) { CancelarLiga412(l); return; }
		if (!l.Completa && (l.Tamanho != 0 || l.Lista.Count < 3)) return;
		var campo = _torneioCfg.Terra;
		l.Palco = new() { Zona = ZoneKey.Premade(campo.Zona), Arena = campo.Arena, Palco = campo };
		if (MapaDaZonaOuCatalogo(l.Palco.Zona) is not { } mapa) { CancelarLiga412(l); return; }
		var lugares = Enumerable.Range(0, l.Lista.Count).Select(i => mapa.PontoLivrePerto(LugarLiga412(l, i))).ToArray();
		if (lugares.Distinct().Count() != lugares.Length || lugares.Any(v => !campo.Arena.ContemEm(v))) { CancelarLiga412(l); return; }
		double limite = l.Regra == Modalidade412.Parelha ? Math.Max(1, l.Lista.Min(c => c.Corpo.Ficha.expressedBP)) : 0;
		l.Contagem = l.EmCampo = true;
		l.Prazo = NowMs() + 5000;
		for (int i = 0; i < l.Lista.Count; i++)
		{
			var c = l.Lista[i];
			ServerPlayer p = c.Corpo;
			c.Letal = p.Combate.Letal;
			c.Origem = p.Pos;
			p.Combate.Letal = false;
			p.QuerSubir = p.QuerDescer = false;
			Transportar(p, l.Palco.Zona, lugares[i]);
			p.Facing = lugares[i].X < campo.Arena.Centro.X ? Facing.East : Facing.West;
			p.Ficha.PoderDaLiga412 = limite;
			p.Ficha.PowerLevel(agoraMs: NowMs());
			CurarPraLuta(p);
			MandarEfeito(p, "torneio_contagem", -1);
			Avisar(p, l.Tamanho > 1 ? $"Lado {c.Lado} · combate em cinco segundos." : "Combate em cinco segundos.");
		}
	}

	private void DevolverLiga412(Competidor412 c)
	{
		if (c.Fora) return;
		c.Fora = true;
		var p = c.Corpo;
		p.Combate.Letal = c.Letal;
		p.Ficha.PoderDaLiga412 = 0;
		p.Ficha.PowerLevel(agoraMs: NowMs());
		MandarEfeito(p, "torneio_contagem", 0);
		if (!_players.TryGetValue(p.Id, out var atual) || atual != p || p.Ficha.dead) return;
		if (p.Zone.Hash == _liga412?.Palco.Zona.Hash)
		{
			Transportar(p, c.Zona, c.Origem);
			CurarPraLuta(p);
		}
	}

	private void CancelarLiga412(Liga412 l)
	{
		foreach (var c in l.Lista)
		{
			if (l.EmCampo) DevolverLiga412(c);
			Avisar(c.Corpo, "Copa cancelada. A arena ou os competidores não estão disponíveis.");
		}
		_liga412 = null;
	}

	private static int? Veredito412(IEnumerable<Competidor412> todos, bool acabou)
	{
		var placar = todos.Where(x => !x.Fora).GroupBy(x => x.Lado)
			.Select(g => (Lado: g.Key, Vida: g.Sum(x => x.Corpo.Ficha.HP))).OrderByDescending(s => s.Vida).ToList();
		if (placar.Count == 0) return 0;
		if (placar.Count == 1) return placar[0].Lado;
		if (!acabou) return null;
		return placar[0].Vida == placar[1].Vida ? 0 : placar[0].Lado;
	}

	private static bool PassouDaLinha412(Arena arena, ServerPlayer p, bool todos) =>
		(todos || !p.Voando) && !arena.ContemEm(p.Pos);

	private void JulgarLiga412()
	{
		if (_liga412 is not { EmCampo: true } l) return;
		long agora = NowMs();
		foreach (var c in l.Lista)
		{
			var p = c.Corpo;
			if (c.Fora) continue;
			bool fora = PassouDaLinha412(l.Palco.Arena, p, l.Tamanho == 0);
			bool irregular = l.Regra == Modalidade412.Marcial && !SemPoderes412(p);
			if (!c.Desistiu && !p.Ficha.KO && !p.Ficha.dead && !fora && !irregular && p.Zone.Hash == l.Palco.Zona.Hash) continue;
			Avisar(p, fora ? "Ring-out! Você saiu da arena." : "Você foi eliminado da copa.");
			DevolverLiga412(c);
		}
		if (l.Contagem)
		{
			if (agora < l.Prazo) return;
			l.Contagem = false;
			l.Prazo = agora + (long)(_torneioCfg.LutaSegundosMax * 1000);
			foreach (var c in l.Lista.Where(c => !c.Fora))
			{
				MandarEfeito(c.Corpo, "torneio_contagem", 0);
				Avisar(c.Corpo, "Comecem! Vence o último lado em pé ou a maior soma de vida no fim do tempo.");
			}
		}
		if (Veredito412(l.Lista, agora >= l.Prazo) is not { } lado) return;
		foreach (var c in l.Lista) DevolverLiga412(c);
		_liga412 = null;
		var premiados = l.Lista.Where(c => c.Lado == lado && !c.Desistiu && c.Lutou).ToList();
		if (premiados.Count == 0)
		{
			Anunciar412($"A copa {l.Nome} terminou sem campeão. Houve empate ou faltou troca de golpes.");
			return;
		}
		foreach (var c in premiados)
		{
			string escola = l.Regra is Modalidade412.Escolas or Modalidade412.Discipulos ? c.Escola : "";
			VitoriaLiga412(c.Corpo, l.Nome, escola);
		}
		SalvarMundo412();
	}

	private void VitoriaLiga412(ServerPlayer p, string nome, string escola, string? quem = null)
	{
		var d = ArtesDoMundo412;
		if (!d.Placar.TryGetValue(p.Assinatura, out var palmares)) d.Placar[p.Assinatura] = palmares = new();
		palmares.Nome = p.Name;
		palmares.Vitorias++;
		bool estreia = palmares.Titulos.Add(nome);
		string casa = "";
		if (d.Escolas.TryGetValue(escola, out var e)) { e.Vitorias++; casa = e.Nome; }
		d.Historico.Add(new() { Nome = p.Name, Modalidade = nome, Data = NowMs(), Escola = casa });
		if (d.Historico.Count > 256) d.Historico.RemoveAt(0);
		ProvaDeFaixa412(p);
		if (estreia) Premiar412(p, "campeao");
		Anunciar412($"Campeão da liga · {quem ?? p.NomeVisto} · {nome}");
	}

	/// <summary>(2026-12-24, o pedido 484) <paramref name="quem"/> e o nome dele na chave: o jornal conta o campeao que o chat acabou de anunciar.</summary>
	private void CampeaoClassico412(ServerPlayer p, string nome, string quem)
	{
		if (!_aberto412 || _limpezaEmCurso || !EhJogador(p)) return;
		VitoriaLiga412(p, nome, "", quem);
		SalvarMundo412();
	}

	private void TickCombate412(long agora)
	{
		if (_liga412 is not { } l) return;
		if (!l.EmCampo)
		{
			if (!InscricaoValida412(l)) CancelarLiga412(l);
			else if (l.Completa || (l.Tamanho == 0 && l.Lista.Count >= 3 && agora + 3000 >= l.Prazo)) IniciarLiga412(l);
			return;
		}
		foreach (var p in ZoneList(l.Palco.Zona.Hash).ToList())
			if (EhJogador(p) && !NaLiga412(p) && !p.Deitado && l.Palco.Arena.ContemEm(p.Pos))
				Transportar(p, l.Palco.Zona, PontoForaDaArena(l.Palco, p.Pos));
	}

	private void SairCombate412(ServerPlayer p)
	{
		_atividade412.Remove(p.Id);
		_agiu412.Remove(p.Id);
		_pratica412.Remove(p.Id);
		if (_liga412 is not { } l || l.Lista.Find(x => x.Corpo == p) is not { } c) return;
		if (l.EmCampo)
		{
			c.Desistiu = true;
			DevolverLiga412(c);
		}
		else
		{
			l.Lista.Remove(c);
			if (l.Lista.Count == 0) _liga412 = null;
		}
	}

	private void LimparCombate412()
	{
		if (_liga412 is { EmCampo: true } l)
			foreach (var c in l.Lista) DevolverLiga412(c);
		_liga412 = null;
		_atividade412.Clear();
		_agiu412.Clear();
		_pratica412.Clear();
	}

	private void AcoesLiga412(ServerPlayer p, string acao)
	{
		if (_liga412 is not { } l)
		{
			if (acao.StartsWith("copa_", StringComparison.Ordinal) && int.TryParse(acao.AsSpan(5), out int i) && (uint)i < Copas412.Length)
				Candidatar412(p, new((Modalidade412)i, NowMs()), 1);
			return;
		}
		if (acao == "desistir" && l.Procurar(p) is { } c)
		{
			if (l.EmCampo) { c.Desistiu = true; DevolverLiga412(c); }
			else { l.Lista.Remove(c); if (l.Lista.Count == 0) _liga412 = null; }
		}
		else if (acao == "comecar" && l.Tamanho == 0 && l.Lista.Count >= 3 && l.Lista[0].Corpo == p) IniciarLiga412(l);
		else if (acao is "azul" or "ouro") Candidatar412(p, l, acao == "azul" ? 1 : 2);
	}

	private void MenuCombate412(ServerPlayer p, string aba, string acao, string texto, Tela412 t)
	{
		if (aba == "dojo") { MenuEscola412(p, acao, texto, t); return; }
		if (acao.Length > 0) AcoesLiga412(p, acao);
		if (_liga412 is { } l)
		{
			t.Linha($"Liga · {l.Nome} · {Math.Max(0, l.Prazo - NowMs()) / 1000} s");
			t.Linha(l.EmCampo ? "Combate em curso" : "Inscrições abertas");
			foreach (var c in l.Lista)
			{
				if (c.Fora) t.Linha($"Eliminado · {c.Corpo.NomeVisto}");
				else if (l.Regra == Modalidade412.Planetas) t.Linha($"{c.Corpo.NomeVisto} representa {c.Zona.Name}");
				else if (l.Regra == Modalidade412.Racial) t.Linha($"{c.Corpo.NomeVisto} · raça {c.Raca}");
				else t.Linha(l.Tamanho > 1 ? $"Lado {c.Lado} · {c.Corpo.NomeVisto}" : c.Corpo.NomeVisto);
			}
			if (l.Procurar(p) != null)
			{
				if (!l.EmCampo && l.Tamanho == 0 && l.Lista.Count >= 3 && l.Lista[0].Corpo == p) t.Botao("comecar", "Iniciar sobrevivência");
				t.Botao("desistir", "Sair da copa");
			}
			else if (!l.EmCampo)
			{
				if (l.Tamanho > 1) t.Botao("azul", "Entrar no lado 1");
				t.Botao("ouro", l.Tamanho > 1 ? "Entrar no lado 2" : "Entrar na copa");
			}
		}
		else if (_torneio != null || ArenaComOCell) t.Linha("A arena está reservada para o torneio oficial.");
		else for (int i = 0; i < Copas412.Length; i++) t.Botao($"copa_{i}", $"Abrir copa · {Copas412[i]}");
		t.Linha("Inscrição na Terra. Interplanetária aceita um lutador por planeta. Copa racial reúne a mesma raça.");
		t.Linha("Discípulos precisam da indicação do mestre ou de faixa de escola local. A Copa dos Dojos reúne escolas diferentes.");
		t.Linha("Artes marciais exige repouso, sem voo, formas ou Ki. Sobrevivência reúne 3 a 16. Sair da arena elimina até no ar.");
		t.Linha("Golpes não letais. Só pontua quem trocar golpes. Fora da sobrevivência, tocar o chão fora elimina.");
		t.Linha("Ranking do wipe");
		var d = ArtesDoMundo412;
		int lugar = 0;
		foreach (var x in d.Placar.Values.OrderByDescending(x => x.Vitorias).ThenBy(x => x.Nome).Take(15))
			t.Linha($"#{++lugar} · {x.Nome} · {x.Vitorias} vitórias");
		if (d.Placar.TryGetValue(p.Assinatura, out var eu))
			foreach (string titulo in eu.Titulos) t.Linha($"Seu título · Campeão de {titulo}");
		t.Linha("Últimos campeões");
		foreach (var r in d.Historico.AsEnumerable().Reverse().Take(12))
		{
			string data = DateTimeOffset.FromUnixTimeMilliseconds(r.Data).ToString("dd/MM HH:mm");
			t.Linha($"{data} UTC · {r.Nome} venceu {r.Modalidade}");
		}
	}
}
