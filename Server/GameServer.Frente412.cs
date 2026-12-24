using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) O livro guarda a campanha. Cada corpo de combate pertence somente a esta sessao do servidor.
	private enum Evento412 { Quadrilha, Frota, Meteoro, Vulcao, Anomalia, Gigante, Fenda, Vinganca, Eco }
	private static readonly string[] NomesDeEvento412 =
		["Ocupação", "Invasão alienígena", "Chuva de meteoros", "Erupção", "Anomalia gravitacional", "Colosso", "Fenda dimensional", "A revanche", "O reflexo divino"];
	private static readonly string[] Bandos412 = ["Ordem do Eclipse", "Consórcio Órion", "Coroa de Cinza", "Legião Violeta"];
	private sealed class Frente412
	{
		public Evento412 Tipo;
		public ModeloEco412? Espelho;
		public int Serie, Etapa, Restam, Dominio, Defesas, Vezes;
		public float X, Y;
		public long Ate, Proximo;
		public string Raca = "", Genero = "";
		public Jandirus.Core.Appearance.Appearance Visual = new();
		public string Grupo = "", Inimigo = "", Chefe = "", Refem = "", Planeta = "";
		public HashSet<string> Participantes = [], Cumplices = [];
		public Vec2 Local() => new(X, Y);
		public bool Campo() => Tipo is Evento412.Meteoro or Evento412.Vulcao or Evento412.Anomalia or Evento412.Fenda;
		public bool Exercito() => Tipo is Evento412.Quadrilha or Evento412.Frota;
		public string Nome() => NomesDeEvento412[(int)Tipo];
		public string Categoria() => Tipo switch
		{
			Evento412.Quadrilha => "organizacao", Evento412.Frota => "invasao", Evento412.Vinganca => "arqui", Evento412.Eco => "eco", _ => "desastre"
		};
	}
	private sealed class Destacamento412
	{
		public required ZoneKey Zona;
		public readonly List<ServerPlayer> Guardas = [];
		public ServerPlayer? Refem;
		public Vec2 Antes;
		public int Baixas;
		public bool Derrotado;
	}
	private readonly Dictionary<ulong, Destacamento412> _corpos412 = [];
	private static bool EmCurso412(Frente412 f, long agora) => f.Ate > agora;
	private bool Crise412(ZoneKey zona, out Vec2 local)
	{
		local = default;
		if (!_m412.Frentes.TryGetValue(zona.Hash, out var f) || !EmCurso412(f, NowMs())) return false;
		local = f.Local();
		return true;
	}
	private double CampoDaCrise412(ServerPlayer p) =>
		_m412.Frentes.TryGetValue(p.Zone.Hash, out var f) && f.Tipo == Evento412.Anomalia && EmCurso412(f, NowMs())
			&& (p.Pos - f.Local()).Length <= 11 * ZoneCollision.TileSize ? 5 : 0;

	private static int Periodo412(long idade, bool avancou) =>
		Math.Max(avancou ? 1 : 0, idade switch { >= 15 => 4, >= 11 => 3, >= 7 => 2, >= 3 => 1, _ => 0 });

	private int FaseDoMundo412() => Periodo412(Math.Max(0, NowMs() - _m412.Inicio) / 86_400_000, CorteDaSaga.DepoisDeVegeta);
	private static Evento412 Sorteio412(int fase, int dado, bool divino)
	{
		if (divino && dado < 12) return Evento412.Eco;
		if (dado < 32) return Evento412.Quadrilha;
		if (dado < 47) return fase >= 1 || dado > 44 ? Evento412.Frota : Evento412.Quadrilha;
		if (dado < 60) return Evento412.Meteoro;
		if (dado < 72) return Evento412.Vulcao;
		if (dado < 82) return Evento412.Anomalia;
		if (dado < 91) return fase >= 2 || dado == 90 ? Evento412.Gigante : Evento412.Meteoro;
		return fase >= 3 || dado == 99 ? Evento412.Fenda : Evento412.Quadrilha;
	}

	private bool DaMesmaFrente412(ServerPlayer npc, ServerPlayer p)
	{
		if (!_corpos412.TryGetValue(npc.Zone.Hash, out var d) || !d.Guardas.Contains(npc)) return false;
		if (d.Refem == p) return true;
		return EhJogador(p) && _m412.Frentes.TryGetValue(npc.Zone.Hash, out var f) && f.Exercito()
			&& _m412.Pessoas.TryGetValue(p.Assinatura, out var a) && f.Grupo == a.Faccao && !ProvocouOVilao(npc, p);
	}

	private static double PoderDoRetorno412(double inicial, double atual, int vezes) =>
		Math.Max(1, 0.60 * inicial + 0.40 * atual) * (1 + Math.Min(vezes, 5) * 0.12);

	private void AbrirFrente412(ZoneKey z, Frente412 anterior, long agora, ServerPlayer[] gente)
	{
		int dado = Random.Shared.Next(100);
		bool eco = dado < 12 && !_m412.Frentes.Values.Any(x => x.Tipo == Evento412.Eco && EmCurso412(x, agora)) && PodeEco412();
		int fase = FaseDoMundo412();
		var tipo = Sorteio412(fase, dado, eco);
		var procurado = gente.FirstOrDefault(p => _m412.Pessoas.TryGetValue(p.Assinatura, out var a) && a.Arqui != "" && !a.Perdoar
			&& agora >= a.Volta && !_m412.Frentes.Values.Any(x => x.Inimigo == p.Assinatura && EmCurso412(x, agora)));
		if (tipo != Evento412.Eco && procurado != null) tipo = Evento412.Vinganca;
		var bairros = CidadesDoCerco(z).ToArray();
		if (bairros.Length == 0) return;
		var cidade = bairros[Random.Shared.Next(bairros.Length)];
		Vec2 lugar = PontoNaCidade(z, cidade, ++_lugarDosViloes);
		if (NaZonaSeguraDoNascimento(z, lugar) || DentroDeBase(z, lugar))
		{
			if (LugarDeVilao(z) is not { } outro || NaZonaSeguraDoNascimento(z, outro)) { anterior.Proximo = agora + 60_000; return; }
			lugar = outro;
		}
		string grupo = anterior.Dominio > 0 ? anterior.Grupo : Bandos412[Random.Shared.Next(Bandos412.Length)];
		var f = new Frente412
		{
			Tipo = tipo, X = lugar.X, Y = lugar.Y, Planeta = NomeDoPlaneta(z.Name), Serie = ++_m412.Serie, Grupo = grupo,
			Dominio = anterior.Dominio, Ate = agora + (tipo == Evento412.Eco ? 1_800_000 : 900_000), Vezes = anterior.Vezes + 1
		};
		if (tipo == Evento412.Vinganca && procurado != null)
		{
			f.Inimigo = procurado.Assinatura;
			f.Grupo = FamaDe412(procurado).Origem;
			f.Chefe = FamaDe412(procurado).Arqui;
		}
		f.Restam = tipo switch
		{
			Evento412.Eco or Evento412.Gigante => 1, Evento412.Vinganca => 1 + Math.Min(3, _m412.Pessoas[f.Inimigo].Vingancas),
			Evento412.Frota => 5 + f.Dominio, Evento412.Quadrilha => 3 + f.Dominio, _ => 3
		};
		_m412.Frentes[z.Hash] = f;
		_alterado412 = true;
		Anunciar412($"{f.Nome()} em {f.Planeta}. Consulte os alertas em P → World.");
	}

	private void Mobilizar412(Frente412 f, Destacamento412 d)
	{
		if (f.Campo() || d.Derrotado) return;
		var z = d.Zona;
		if (MapaDaZonaOuCatalogo(z) is not { } mapa) return;
		d.Guardas.RemoveAll(n => !_players.TryGetValue(n.Id, out var corpo) || corpo != n || n.Ficha.dead || n.Ficha.KO);
		if (d.Guardas.Count >= f.Restam) return;
		var a = _m412.Pessoas.GetValueOrDefault(f.Inimigo);
		if (f.Tipo == Evento412.Vinganca && a == null) { f.Ate = 1; return; }
		double media = Math.Max(1, MediaDoPlaneta(z));
		if (_moldes?.Get(VilaoAvulso.Molde) is not { } baseNpc) return;
		for (int i = d.Guardas.Count; i < f.Restam; i++)
		{
			Vec2 onde = mapa.PontoLivrePerto(f.Local() + new Vec2((i % 3 - 1) * 48, i / 3 * 48));
			if (NaZonaSeguraDoNascimento(z, onde) || DentroDeBase(z, onde)) onde = f.Local();
			if (NaZonaSeguraDoNascimento(z, onde) || DentroDeBase(z, onde)) { f.Ate = 1; return; }
			if (f.Tipo == Evento412.Eco)
			{
				if (NascerEco412(z, onde) is { } eco) { f.Chefe = eco.Name; d.Guardas.Add(eco); }
				else f.Ate = 1;
				break;
			}
			var molde = baseNpc.Copiar();
			bool lider = i == 0 && f.Defesas == 0;
			if (lider && a != null)
			{
				molde.Racas = [a.RacaArqui];
				molde.Generos = [a.GeneroArqui];
				molde.Inteligencia = Math.Min(100, 55 + 10 * a.Vingancas);
				molde.MarcosBase += 2 * a.Vingancas;
				molde.ChanceDeKi = 1;
				molde.EscadaAutomatica = a.Vingancas >= 1;
				molde.AscendePorDecisao = true;
				molde.Maestria = Math.Min(100, 25 * a.Vingancas);
			}
			if (f.Tipo == Evento412.Gigante) molde.Corpulento = true;
			var n = NascerNpc(molde.Id, z, onde, ++_lugarDosViloes, media, moldeDaSala: molde);
			if (n?.Papel == null) { f.Ate = 1; return; }
			if (lider)
			{
				if (f.Chefe == "") f.Chefe = n.Name;
				n.Name = f.Chefe;
				if (a != null)
				{
					n.Visual = a.VisualArqui.Copiar();
					TrocarAparencias(n);
				}
				f.Raca = n.Race;
				f.Genero = n.Genero;
				f.Visual = n.Visual.Copiar();
				if (a != null)
				{
					var alvo = ZoneList(z.Hash).FirstOrDefault(p => EhJogador(p) && p.Assinatura == f.Inimigo);
					CravarOPoder(n, PoderDoRetorno412(a.Poder, alvo?.Ficha.BP ?? a.Poder, a.Vingancas));
					if (alvo != null)
					{
						n.UltimoAgressor = alvo.Id;
						n.RancorAte = f.Ate;
						Falar(n, Protocol.Fala.Diz, $"{alvo.NomeVisto}, reconhece esta cicatriz? Voltei por você.");
					}
				}
				else CravarOPoder(n, media * (f.Tipo == Evento412.Gigante ? 2.5 : 1.25));
			}
			else CravarOPoder(n, media * 0.65);
			IniciarCerco(n);
			d.Guardas.Add(n);
		}
	}

	private void BaixaFrente412(ServerPlayer p, ServerPlayer alvo)
	{
		if (!_corpos412.TryGetValue(alvo.Zone.Hash, out var d) || !d.Guardas.Remove(alvo)) return;
		var f = _m412.Frentes[alvo.Zone.Hash];
		f.Participantes.Add(p.Assinatura);
		f.Cumplices.Remove(p.Assinatura);
		if (f.Exercito() && FamaDe412(p).Faccao == f.Grupo) FamaDe412(p).Faccao = "";
		if (alvo.Name == f.Chefe) f.Defesas++;
		f.Restam--;
		d.Baixas++;
		if (f.Restam <= 0) d.Derrotado = true;
		_caidos412.Add(alvo);
		_alterado412 = true;
	}
	private readonly HashSet<ServerPlayer> _caidos412 = [];

	private void SoltarRefem412(Destacamento412 d)
	{
		if (d.Refem is { } morador && _players.GetValueOrDefault(morador.Id) == morador && morador.Zone.Equals(d.Zona) && !morador.Ficha.dead)
			morador.Pos = d.Antes;
		d.Refem = null;
	}
	private void TerminarFrente412(Frente412 f, Destacamento412 d, long agora)
	{
		bool salva = f.Restam == 0;
		SoltarRefem412(d);
		foreach (var n in d.Guardas)
			if (_players.GetValueOrDefault(n.Id) == n) RemoverNpc(n);
		_corpos412.Remove(d.Zona.Hash);
		if (f.Exercito()) f.Dominio = Math.Clamp(f.Dominio + (salva ? -1 : 1), 0, 3);
		f.Ate = 0;
		f.Proximo = agora + (f.Dominio > 0 ? 600_000 : 1_200_000);
		if (f.Inimigo != "" && _m412.Pessoas.TryGetValue(f.Inimigo, out var a))
		{
			a.Vingancas = Math.Min(5, a.Vingancas + 1);
			a.Volta = agora + 86_400_000;
			a.Perdoar = salva && f.Participantes.Contains(f.Inimigo);
			if (a.Perdoar) a.Tregua = f.Serie;
		}
		CriseCidade412(d.Zona, f.Local(), salva);
		foreach (var p in ZoneList(d.Zona.Hash).Where(p => EhJogador(p) && p.Peer != null).ToArray())
		{
			string sig = p.Assinatura;
			if (!(salva ? f.Participantes : f.Cumplices).Contains(sig)) continue;
			var fama = FamaDe412(p);
			if (!salva && fama.Faccao != f.Grupo) continue;
			if (!salva) fama.Grau++;
			else
			{
				VitoriaCidade412(p, f.Categoria());
				if (f.Exercito() && fama.Arqui == "")
				{
					fama.Arqui = f.Chefe;
					fama.RacaArqui = f.Raca;
					fama.GeneroArqui = f.Genero;
					fama.VisualArqui = f.Visual.Copiar();
					fama.Origem = f.Grupo;
					fama.Poder = p.Ficha.BP;
					fama.Volta = agora + 86_400_000;
				}
			}
			Premiar412(p, f.Categoria());
		}
		Anunciar412(salva ? $"{f.Planeta} superou a crise. O comércio volta a funcionar." : $"A crise deixou danos em {f.Planeta}. A cidade precisa de ajuda.");
		_alterado412 = true;
	}

	private void TickFrentes412(long agora)
	{
		foreach (var n in _caidos412.ToArray())
		{
			if (_players.GetValueOrDefault(n.Id) == n)
			{
				if (n.Ficha.KO && !n.Ficha.dead) continue;
				RemoverNpc(n);
			}
			_caidos412.Remove(n);
		}
		var mundos = _players.Values.Where(p => p.Peer != null && EhJogador(p) && !p.Ficha.dead && !NaLiga412(p))
			.GroupBy(p => p.Zone.Hash).ToDictionary(g => g.Key, g => g.ToArray());
		foreach (var (hash, gente) in mundos)
		{
			ZoneKey z = gente[0].Zone;
			if (!CidadesDoCerco(z).Any()) continue;
			if (!_m412.Frentes.TryGetValue(hash, out var f))
			{
				_m412.Frentes[hash] = new Frente412 { Proximo = agora + 240_000 };
				continue;
			}
			if (f.Ate == 0 && agora >= f.Proximo) AbrirFrente412(z, f, agora, gente);
			f = _m412.Frentes[hash];
			if (f.Ate != 0 && !_corpos412.ContainsKey(hash)) _corpos412.Add(hash, new Destacamento412 { Zona = z });
		}
		foreach (var (hash, d) in _corpos412.ToArray())
		{
			var f = _m412.Frentes[hash];
			if (f.Restam <= 0 || agora >= f.Ate) { TerminarFrente412(f, d, agora); continue; }
			if (!mundos.TryGetValue(hash, out var gente)) continue;
			Mobilizar412(f, d);
			if (f.Exercito() && f.Etapa == 0 && d.Refem == null)
			{
				d.Refem = ZoneList(hash).FirstOrDefault(p => MoradorDoCerco(p) && !_postosCidade412.ContainsValue(p.Id) && !p.Deitado && !NaZonaSegura(p)
					&& TreinoDeAmizadeDe(p) == null && (p.Pos - f.Local()).Length < 700);
				if (d.Refem is { } r) { d.Antes = r.Pos; f.Refem = r.Name; }
			}
			if (d.Refem != null && !d.Refem.Ficha.dead && d.Refem.Zone.Equals(d.Zona)) d.Refem.Pos = f.Local();
			foreach (var n in d.Guardas)
			{
				if (f.Tipo == Evento412.Eco) TickEco412(n);
				foreach (var p in gente)
				{
					if (!AtacouHaPouco(p, n) || !AgiuEmCombate412(p)) continue;
					f.Participantes.Add(p.Assinatura);
					f.Cumplices.Remove(p.Assinatura);
					Credito412(p, f.Tipo == Evento412.Vinganca ? 85 : f.Tipo == Evento412.Quadrilha ? 75 : 80);
				}
			}
		}
	}
}
