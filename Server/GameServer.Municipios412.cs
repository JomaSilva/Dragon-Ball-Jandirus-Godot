using Jandirus.Core.Npc;
using Jandirus.Core.Tech;
using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) No pouso, a colisao da nave ocupa a celula do casco. A obra espera ate ela sair.
	private static bool NaveNaObra412(List<Nave> naves, int x, int y, int largura, int altura)
	{
		foreach (var nave in naves)
		{
			var (cx, cy) = CatalogoDeObras.Celula(nave.X, nave.Y);
			if (cx >= x && cx < x + largura && cy >= y && cy < y + altura) return true;
		}
		return false;
	}

	// (2026-12-16, o pedido 412) A mobilia privada, a entrada de uma base e os corpos presentes impedem a obra. Nada de fechar parede em alguem.
	private List<(int X, int Y)> Ruinas412(Praca412 q)
	{
		var zona = q.Zona;
		var ruinas = new List<(int X, int Y)>();
		if (!_cenarioCaido.TryGetValue(ChaveDeEstado(zona), out var caiu) || caiu.Count == 0) return ruinas;
		var z = _bases.GetValueOrDefault(zona.Hash) ?? new BaseDaZona { Zona = zona };
		var ocupadas = _noChao.Where(o => !o.DoMapa && o.Zona.Equals(zona)).Select(o => CatalogoDeObras.Celula(o.X, o.Y));
		var caixas = VilaoAvulso.CaixasDasBases(z.Celulas.Keys.Union(ocupadas));
		var naves = NavesParadasEm(zona);
		foreach (var c in q.Planta.Casas)
		{
			if (NaveNaObra412(naves, c.X, c.Y, c.Largura, c.Altura)) continue;
			bool toma = caixas.Any(b => c.X <= b.X1 && c.X + c.Largura > b.X0 && c.Y <= b.Y1 && c.Y + c.Altura >= b.Y0);
			if (toma || ZoneList(zona.Hash).Any(p => p.Pos.X >= (c.X - 1) * Tile412 && p.Pos.X <= (c.X + c.Largura + 1) * Tile412
				&& p.Pos.Y >= (c.Y - 1) * Tile412 && p.Pos.Y <= (c.Y + c.Altura + 1) * Tile412)) continue;
			for (int y = c.Y; y < c.Y + c.Altura; y++)
				for (int x = c.X; x < c.X + c.Largura; x++)
					if (c.Contem(x, y) && caiu.Contains((x, y))) ruinas.Add((x, y));
			if (ruinas.Count != 0) break;
		}
		return ruinas;
	}

	private void Reerguer412(ZoneKey zona, List<(int X, int Y)> partes)
	{
		if (partes.Count == 0 || !_cenarioCaido.TryGetValue(ChaveDeEstado(zona), out var caiu)) return;
		var mapa = MapaDaZonaOuCatalogo(zona);
		var vista = MapaDaVista(zona);
		var abertas = _portasAbertas.GetValueOrDefault(ChaveDeEstado(zona));
		foreach (var (x, y) in partes)
		{
			if (!caiu.Remove((x, y)) || abertas?.ContainsKey((x, y)) == true) continue;
			mapa?.Fechar(x, y);
			vista?.Fechar(x, y);
		}
		MandarLimpezaDeCenario(zona);
		foreach (var jogador in ZoneList(zona.Hash))
		{
			if (jogador.Peer == null) continue;
			MandarPortas(jogador);
			if (caiu.Count > 0) MandarCenario(jogador);
		}
	}

	private static void Impacto412(Municipio412 m, bool salva)
	{
		if (salva)
		{
			m.Prosperidade = Math.Min(100, m.Prosperidade + 5);
			m.Seguranca = Math.Min(100, m.Seguranca + 5);
			m.Populacao = Math.Min(1000, m.Populacao + 10);
			return;
		}
		int perda = Math.Max(1, 5 - m.Seguranca / 20);
		m.Danos = Math.Min(20, m.Danos + perda);
		m.Prosperidade = Math.Max(0, m.Prosperidade - 5 * perda);
		m.Seguranca = Math.Max(0, m.Seguranca - 10);
		m.Tecnologia = Math.Max(0, m.Tecnologia - 3 * perda);
		m.Populacao = Math.Max(10, m.Populacao - 10 * perda);
	}

	private void CriseCidade412(ZoneKey zona, Vec2 local, bool salva)
	{
		if (MaisPerto412(zona, local) is not { } q || !CidadePronta412()) return;
		Impacto412(AbrirPraca412(Registro412, q), salva);
		if (!salva) Anunciar412($"A praça de {q.Nome} precisa de ajuda para a reconstrução.");
		_alterado412 = true;
	}

	private static void Ajudar412(Municipio412 m, ServerPlayer p) =>
		m.Contribuicoes[p.Assinatura] = Math.Min(30, m.Contribuicoes.GetValueOrDefault(p.Assinatura) + 1);

	private static int Tarifa412(Municipio412 m) => 125 + 10 * m.Danos - m.Prosperidade / 2;
	private static bool Servico412(Municipio412 m, ServerPlayer p, string acao, Tela412? tela = null)
	{
		var f = p.Ficha;
		bool autorizado = acao switch
		{
			"hospital" => p.Combate.Corpo.Partes.Any(x => !x.Decepado && x.Vida < x.VidaMax),
			"academia" => f.stamina < f.maxstamina,
			"laboratorio" => f.techskill < CatalogoDeObras.TechMaximoDoDm,
			_ => false
		};
		if (!autorizado || !MoverLote412(p, new("Zeni", Tarifa412(m)), false, tela)) return false;
		if (acao == "hospital") { p.Combate.Corpo.Curar(25 + m.Tecnologia); p.Combate.SincronizarVida(); }
		if (acao == "academia") f.stamina = Math.Min(f.maxstamina, f.stamina + f.maxstamina * (.25 + m.Tecnologia / 200.0));
		if (acao == "laboratorio") f.Estudar(25 + m.Tecnologia);
		m.Fundo = Math.Min(100_000, m.Fundo + 10);
		return true;
	}

	// (2026-12-16, o pedido 412) O frete embarca junto com o piloto ou o passageiro. A chave do casco inclui a data de construcao.
	private static bool Voo412(Frete412 f, string origem, string destino, int id, long data, bool aBordo)
	{
		if (f.Chegou || id <= 0) return false;
		if (aBordo && origem == f.Origem && destino == "*")
		{
			f.Nave = id;
			f.Casco = data;
			return true;
		}
		if (f.Nave != id || f.Casco != data) return false;
		f.Chegou = aBordo && origem == "*" && destino == f.Destino;
		f.Nave = 0;
		f.Casco = 0;
		return true;
	}

	// (2026-12-16, o pedido 412) O pouso encerra todos os fretes daquele casco, inclusive os de quem saiu no caminho.
	private static bool ConferirFretes412(LivroUrbano412 livro, HashSet<string> viajantes, string origem, string destino, int id, long data)
	{
		bool mudou = false;
		foreach (var (titular, frete) in livro.Fretes)
			mudou |= Voo412(frete, origem, destino, id, data, viajantes.Contains(titular));
		return mudou;
	}

	private void ViagemCidade412(Nave n, ZoneKey antes, ServerPlayer? piloto = null)
	{
		if (Espaco.EhEspaco(antes) == Espaco.EhEspaco(n.Zona) || !CidadePronta412() || Registro412.Fretes.Count == 0) return;
		var viajantes = new HashSet<string>();
		if (piloto != null) viajantes.Add(piloto.Assinatura);
		if (NaveGrande.EhNaveGrande(n.Tipo))
			foreach (var p in ZoneList(NaveGrande.ZonaDoInterior(n.Id).Hash))
				if (p.Peer != null) viajantes.Add(p.Assinatura);
		string origem = Espaco.EhEspaco(antes) ? "*" : antes.Kind == ZoneKey.KindPremade ? antes.Name : "";
		string destino = Espaco.EhEspaco(n.Zona) ? "*" : n.Zona.Kind == ZoneKey.KindPremade ? n.Zona.Name : "";
		if (ConferirFretes412(Registro412, viajantes, origem, destino, n.Id, n.ErguidaEm)) SalvarMundo412();
	}

	private static int PrecoFrete412(Municipio412 m, string destino) =>
		250 + m.Populacao + 3 * m.Prosperidade + 50 * m.Acordos.GetValueOrDefault(destino);

	private static bool Despachar412(LivroUrbano412 livro, Praca412 q, ServerPlayer p, string destino)
	{
		if (livro.Fretes.ContainsKey(p.Assinatura) || destino == q.Zona.Name || !Pracas412.Any(x => x.Zona.Name == destino)) return false;
		if (!MoverLote412(p, new("Recursos", 200), false)) return false;
		livro.Fretes[p.Assinatura] = new() { Origem = q.Zona.Name, Destino = destino };
		return true;
	}

	private static bool EntregarFrete412(LivroUrbano412 livro, Praca412 q, ServerPlayer p)
	{
		if (!livro.Fretes.TryGetValue(p.Assinatura, out var f) || !f.Chegou || f.Destino != q.Zona.Name) return false;
		var m = AbrirPraca412(livro, q);
		if (!MoverLote412(p, new("Zeni", PrecoFrete412(m, f.Origem)), true)) return false;
		foreach (var cidade in Pracas412.Where(c => c.Zona.Name == f.Origem || c.Zona.Name == f.Destino))
		{
			var outra = AbrirPraca412(livro, cidade);
			string parceiro = cidade.Zona.Name == f.Origem ? f.Destino : f.Origem;
			outra.Acordos[parceiro] = Math.Min(10, outra.Acordos.GetValueOrDefault(parceiro) + 1);
			outra.Prosperidade = Math.Min(100, outra.Prosperidade + 2);
		}
		Ajudar412(m, p);
		return livro.Fretes.Remove(p.Assinatura);
	}

	// (2026-12-16, o pedido 412) So os turnos e as missoes vao ao disco. Os corpos sao refeitos pelo mesmo molde ao reabrir a cidade.
	private readonly Dictionary<string, int> _postosCidade412 = [];
	private readonly Dictionary<int, int> _guiasCidade412 = [];
	private static string Turno412(Praca412 q, string dono) => q.Chave + ":" + dono;
	private static string Expedicao412(string dono) => "g:" + dono;

	private ServerPlayer? NoPosto412(string posto) =>
		_postosCidade412.TryGetValue(posto, out int id) && _players.TryGetValue(id, out var n) && n.Peer == null ? n : null;

	private bool SeguindoGuia412(ServerPlayer npc, double dt)
	{
		if (!_guiasCidade412.TryGetValue(npc.Id, out int id)) return false;
		if (!npc.Ficha.KO && !npc.Ficha.dead && _players.TryGetValue(id, out var guia) && guia.Zone.Equals(npc.Zone)
			&& !guia.Ficha.KO && !guia.Ficha.dead && (guia.Pos - npc.Pos).Length <= 12 * Tile412)
			AndarAteAEspera(npc, guia.Pos, guia, dt);
		else npc.Moving = false;
		return true;
	}

	private void Plantao412(string posto, string funcao, Praca412 q, Vec2 pos, int guia = 0)
	{
		var npc = NoPosto412(posto);
		if (npc == null)
		{
			if (_moldes?.Get("cidadao") is not { } comum || _racas == null || MapaDaZonaOuCatalogo(q.Zona) is not { } mapa) return;
			const string id = "funcionario_412";
			if (_moldes.Get(id) == null)
			{
				var molde = comum.Copiar();
				molde.Id = id;
				molde.Racas = ["Human"];
				molde.Vagueia = false;
				_moldes.Registrar(molde);
			}
			npc = NascerNpc(id, q.Zona, mapa.PontoLivrePerto(pos), Espaco.Hash64(posto));
			if (npc == null) return;
			npc.Name = npc.Ficha.Name = funcao;
			npc.Ficha.Zeni = 0;
			TrocarAparencias(npc);
			_postosCidade412[posto] = npc.Id;
		}
		if (guia != 0) _guiasCidade412[npc.Id] = guia;
	}

	private void EncerrarPosto412(string chave)
	{
		if (NoPosto412(chave) is { } npc) RemoverNpc(npc);
		if (_postosCidade412.Remove(chave, out int id)) _guiasCidade412.Remove(id);
	}

	private bool EmTurno412(Praca412 q, string dono, Sala412 sala, long agora)
	{
		var pos = q.Balcao(sala.Numero);
		if (sala.Turno > agora && NoPosto412(Turno412(q, dono)) is { Ficha.dead: false, Ficha.KO: false } npc
			&& q.Zona.Equals(npc.Zone) && (npc.Pos - pos).Length <= 3 * Tile412) return true;
		return ZoneList(q.Zona.Hash).Any(p => p.Peer != null && p.Assinatura == dono && !p.Ficha.dead && !p.Ficha.KO && (p.Pos - pos).Length <= 3 * Tile412);
	}

	private void TickCidade412(long agora)
	{
		if (!CidadePronta412()) return;
		var ativos = new HashSet<string>();
		foreach (var q in Pracas412)
		{
			if (!Registro412.Municipios.TryGetValue(q.Chave, out var m)) continue;
			Vencer412(m, agora);
			if (ZonaMorta(q.Zona)) continue;
			foreach (var (dono, s) in m.Salas)
			{
				if (s.Turno <= agora) continue;
				string chave = Turno412(q, dono);
				ativos.Add(chave);
				Plantao412(chave, $"Atendente {s.Numero}", q, q.Balcao(s.Numero));
			}
		}
		foreach (var (dono, missao) in Registro412.Missoes.ToArray())
		{
			if (missao.Ate <= agora) { Registro412.Missoes.Remove(dono); continue; }
			if (missao.Grau is not ("D" or "C") || missao.Etapa > 0 || Pracas412.FirstOrDefault(x => x.Chave == missao.Origem) is not { } sede) continue;
			var guia = ZoneList(sede.Zona.Hash).Find(p => p.Peer != null && p.Assinatura == dono);
			if (guia == null || ZonaMorta(sede.Zona)) continue;
			bool escolta = missao.Grau == "C";
			string chave = Expedicao412(dono);
			ativos.Add(chave);
			Plantao412(chave, escolta ? "Pesquisador" : "Desaparecido", sede, escolta ? sede.Ponto() : Campo412(sede), escolta ? guia.Id : 0);
		}
		foreach (string chave in _postosCidade412.Keys.Where(k => !ativos.Contains(k)).ToArray()) EncerrarPosto412(chave);
	}

	private void ReciclarCidade412(string assinatura)
	{
		if (!CidadePronta412() || assinatura.Length == 0) return;
		foreach (var m in Registro412.Municipios.Values)
		{
			m.Salas.Remove(assinatura);
			m.Contribuicoes.Remove(assinatura);
			m.Quadro.RemoveAll(o => o.Dono == assinatura);
			if (m.Prefeito == assinatura) { m.Prefeito = ""; m.Nome = ""; m.Mandato = 0; }
		}
		Registro412.Missoes.Remove(assinatura);
		Registro412.Fretes.Remove(assinatura);
		SalvarMundo412();
	}

	private void LimparCidade412()
	{
		_postosCidade412.Clear();
		_guiasCidade412.Clear();
	}
}
