// (2026-12-16, o pedido 417) A semente da zona distribui os achados. A colheita e o acervo sao do personagem.
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	public sealed class MochilaCampo417
	{
		public Dictionary<string, long> Colhido = [];
		public Dictionary<string, Sala417> Salas = [];
		public HashSet<int> Acervo = [];
		public int[] Ingredientes = new int[9];
		public int[] Rebanho = new int[3];
		public long PratoAte;
		public double Ki, Peso;
	}

	public sealed class Sala417
	{
		public int Funcao, Grau, Bichos, Qualidade;
		// (2026-12-17, o pedido 420) O teto e a trava ficam na sala. O campo e o pedido pendente nao vao ao disco.
		public GravidadeDaObra? Gravidade420;
		public long Ordenha;
		public int X, Y;
		public ulong Zona;
	}

	private sealed record Achado417(int Tipo, int Grau, Vec2 Ponto, int Tema);
	private sealed record Vigia417(ServerPlayer Npc, ZoneKey Zona, string Pessoa, int Premio, long Fim);
	private readonly Dictionary<ulong, List<Achado417>> _trilhas417 = [];
	private readonly Dictionary<int, Vigia417> _guardas417 = [];
	private static readonly string[] Safra417 = ["Feijão de bruma", "Pimenta solar", "Boi de pedra", "Ruínas", "Santuário selado"];
	private static readonly string[] Pecas417 = ["Sino de jade", "Bússola de cobre", "Medalhão do vento", "Olho do vale", "Estrela de âmbar", "Coração de cristal"];
	private static bool Perto417(Vec2 pos, Vec2 alvo) => Vec2.Distance(pos, alvo) <= 3 * ZoneCollision.TileSize;

	private static List<Achado417> Rota417(ulong seed, double g, Func<Random, Vec2?> sortear)
	{
		var rng = new Random(unchecked((int)(seed ^ (seed >> 32))));
		List<Achado417> rota = [];
		int extra = rng.Next(100);
		int[] tipos = [g < 5 ? 0 : 2, 1, rng.Next(3), extra < 18 ? 4 : 3];
		foreach (int tipo in tipos.Take(extra < 65 ? 4 : 3))
		{
			int grau = rng.Next(1, 4);
			if ((g <= 1 && tipo == 0) || (g >= 10 && tipo == 2)) grau = Math.Max(2, grau);
			for (int i = 0; i < 18; i++)
			{
				if (sortear(rng) is not { } pos || rota.Any(a => Vec2.Distance(a.Ponto, pos) < 192)) continue;
				rota.Add(new(tipo, grau, pos, rng.Next(3) + (tipo == 4 ? 3 : 0)));
				break;
			}
		}
		return rota;
	}

	private List<Achado417> Trilha417(ZoneKey z)
	{
		if (ChaveDePlaneta.Da(z) == null || ZonaMorta(z)) return [];
		if (_trilhas417.TryGetValue(z.Hash, out var lista)) return lista;
		if (MapaDaZonaOuCatalogo(z) is not { } mapa || mapa.Width < 12 || mapa.Height < 12) return [];
		if (_trilhas417.Count >= 512) _trilhas417.Clear();
		const int lado = ZoneCollision.TileSize;
		return _trilhas417[z.Hash] = Rota417(z.Hash ^ SeedDoUniverso, FichaDoChao(z).Gravidade, rng =>
		{
			int x = rng.Next(4, mapa.Width - 4), y = rng.Next(4, mapa.Height - 4);
			Vec2 pos = mapa.PontoLivrePerto(new Vec2((x + .5f) * lado, (y + .5f) * lado), 12);
			if (NaZonaSeguraDoNascimento(z, pos) || !mapa.ServeDeChao((int)pos.X / lado, (int)pos.Y / lado)) return null;
			return pos;
		});
	}

	private static bool Colhe417(MochilaCampo417 bolsa, string chave, Achado417 a, bool domar, long agora)
	{
		if (a.Tipo > 2 || bolsa.Colhido.GetValueOrDefault(chave) > agora || domar && a.Tipo != 2) return false;
		ref int total = ref (domar ? ref bolsa.Rebanho[a.Grau - 1] : ref bolsa.Ingredientes[a.Tipo * 3 + a.Grau - 1]);
		if (total >= 999) return false;
		total = Math.Min(999, total + (domar ? 1 : 2));
		bolsa.Colhido[chave] = agora + 1200000;
		return true;
	}

	private void Campo417(ServerPlayer p, string cmd, Tela412 t)
	{
		var b = ViajanteDe412(p).Campo;
		long agora = NowMs();
		foreach (var chave in b.Colhido.Where(k => k.Value <= agora).Select(k => k.Key).ToArray()) b.Colhido.Remove(chave);
		t.Linha("Siga os marcadores. Chegue a até 3 casas e atualize. A safra se renova em 20 min.");
		var trilha = Trilha417(p.Zone);
		if (trilha.Count == 0) t.Linha("Pouse num planeta para explorar.");
		for (int i = 0; i < trilha.Count; i++)
		{
			var a = trilha[i];
			string nome = Safra417[a.Tipo], chave = $"{p.Zone.Hash}/{i}";
			bool perto = Perto417(p.Pos, a.Ponto);
			t.Marca(a.Ponto, nome);
			t.Linha(nome);
			t.Linha(RumoDe(p.Pos, a.Ponto));
			if (a.Tipo < 3)
			{
				if (perto && (cmd == $"campo:colher{i}" || cmd == $"campo:domar{i}"))
					Colhe417(b, chave, a, cmd == $"campo:domar{i}", agora);
				t.Linha($"Qualidade {a.Grau} de 3");
				if (b.Colhido.GetValueOrDefault(chave) > agora)
					t.Linha($"Nova safra em {(b.Colhido[chave] - agora + 59999) / 60000} min");
				else if (perto)
				{
					t.Botao($"campo:colher{i}", a.Tipo == 2 ? "Obter carne" : "Colher");
					if (a.Tipo == 2) t.Botao($"campo:domar{i}", "Domesticar e levar para a fazenda");
				}
				continue;
			}
			t.Linha(Pecas417[a.Tema]);
			if (perto && cmd == $"campo:abrir{i}" && !b.Acervo.Contains(a.Tema))
			{
				if (a.Tipo == 3) b.Acervo.Add(a.Tema);
				else Desafio417(p, a.Ponto, a.Tema, agora);
			}
			if (b.Acervo.Contains(a.Tema)) t.Linha("Já no acervo.");
			else if (_guardas417.TryGetValue(p.Id, out var luta)) t.Marca(luta.Npc.Pos, luta.Npc.Name);
			else if (perto) t.Botao($"campo:abrir{i}", a.Tipo == 3 ? "Investigar as ruínas" : "Enfrentar o guardião");
		}
		t.Linha($"Acervo {b.Acervo.Count}/6 · animais em viagem {b.Rebanho.Sum()}");
		t.Linha("Cada peça comum dá +1% de recuperação de Ki. Cada peça rara dá +2% de maestria de gravidade.");
		foreach (int id in b.Acervo.Order()) if ((uint)id < Pecas417.Length) t.Linha(Pecas417[id]);
	}

	private void Desafio417(ServerPlayer p, Vec2 ponto, int premio, long agora)
	{
		if (_guardas417.ContainsKey(p.Id) || _moldes?.Get("vilao_avulso") is not { } modelo) return;
		bool drone = premio < 0;
		var m = modelo.Copiar();
		m.Id = drone ? "drone417" : "vigia417";
		m.NomesPorRaca = [];
		m.Nome = drone ? "Drone de treino" : "Guardião do santuário";
		m.Nomes = [m.Nome];
		m.Racas = drone ? ["Meta"] : ["Heran"];
		m.BpRelativo = 0;
		double bp = Math.Max(1, p.Ficha.BP * (drone ? .85 : 1.2));
		m.BpMin = m.BpMax = bp;
		m.Tipo = TipoDeNpc.Chefe;
		var npc = NascerNpc(m.Id, p.Zone, ponto, ++_lugarDosViloes, moldeDaSala: m);
		if (npc?.Papel == null) return;
		npc.Papel.DaSaga = true;
		npc.Ficha.KiDeChefe = !drone;
		EnsinarOVooAoNpc(npc);
		CravarOPoder(npc, bp);
		npc.UltimoAgressor = p.Id;
		npc.RancorAte = agora + 300000;
		_guardas417[p.Id] = new(npc, p.Zone, p.Assinatura, premio, npc.RancorAte);
	}

	private void BaixaCampo417(ServerPlayer p, ServerPlayer alvo)
	{
		if (!_guardas417.TryGetValue(p.Id, out var v) || v.Npc != alvo || p.Assinatura != v.Pessoa
			|| !p.Zone.Equals(v.Zona) || v.Fim <= NowMs() || v.Premio < 0) return;
		if (ViajanteDe412(p).Campo.Acervo.Add(v.Premio))
		{
			Avisar(p, Pecas417[v.Premio]);
			_alterado412 = true;
		}
	}

	private void LimparCampo417()
	{
		_trilhas417.Clear();
		foreach (var v in _guardas417.Values.ToArray()) if (_players.GetValueOrDefault(v.Npc.Id) == v.Npc) RemoverNpc(v.Npc);
		_guardas417.Clear();
	}

	private void PontosCampo417(ServerPlayer p, Vestes412 v, long agora)
	{
		if (p.Assinatura == "" || p.Ficha.dead) return;
		foreach (var a in Trilha417(p.Zone))
			if (Vec2.Distance(p.Pos, a.Ponto) <= 1250) v.Pontos.Add((a.Ponto, Safra417[a.Tipo], 50 + a.Tipo));
		// (2026-12-17, o pedido 420) A cabine e uma peca da nave, nao uma base gravada por personagem.
		if (CapitalDoDono420(p)?.Camara420 is { } bordo && Vec2.Distance(p.Pos, Centro417(bordo)) <= 640)
			v.Pontos.Add((Centro417(bordo), Funcoes417[2], 57));
		if (!_m412.Aventuras.Pessoas.TryGetValue(p.Assinatura, out var pessoa)) return;
		foreach (var sala in pessoa.Campo.Salas.Values.Where(s => s.Zona == p.Zone.Hash))
			if (SalaValida417(p, sala) && Vec2.Distance(p.Pos, Centro417(sala)) <= 640)
				v.Pontos.Add((Centro417(sala), Funcoes417[sala.Funcao], 55 + sala.Funcao));
	}
}
