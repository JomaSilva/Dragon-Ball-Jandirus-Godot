using Jandirus.Core.Economia;
using Jandirus.Core.World;
using Atlas = Jandirus.Core.World.AtlasDeAventura412;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) So a volta persiste. Uma instancia encerrada nunca e remontada com um chefe novo para o mesmo premio.
	public sealed class DadosAventura412
	{
		public ulong Sequencia;
		public Dictionary<string, Viajante412> Pessoas = [];
		public Dictionary<int, string> Descobridores = [];
	}

	public sealed class Viajante412
	{
		public MochilaCampo417 Campo = new();
		public Dictionary<string, Caminho412> Campanhas = [];
		public HashSet<string> Cartas = [];
		public HashSet<int> Reliquias = [];
		public Dictionary<int, long> Regresso = [];
		public VoltaDeAventura412? Origem;
	}

	public sealed class VoltaDeAventura412
	{
		public byte Tipo;
		public string Lugar = "";
		public ulong Seed, Instancia;
		public float X, Y;
		public bool Voo;
		public int Casulo;
	}

	private Viajante412 ViajanteDe412(ServerPlayer p)
	{
		var lista = _m412.Aventuras.Pessoas;
		if (!lista.TryGetValue(p.Assinatura, out var ficha)) lista[p.Assinatura] = ficha = new();
		return ficha;
	}

	private void ReciclarAventura412(string assinatura)
	{
		_m412.Aventuras.Pessoas.Remove(assinatura);
		_ofertasDeCarta412.Remove(assinatura);
		foreach (Grupo412 grupo in _grupos412.Values) grupo.Membros.Remove(assinatura);
	}

	private void SairAventura412(ServerPlayer p)
	{
		_ofertasDeCarta412.Remove(p.Assinatura);
		if (GrupoDe412(p) is { } g) g.Membros.Remove(p.Assinatura);
	}

	private void LimparAventura412()
	{
		foreach (Grupo412 g in _grupos412.Values) RetirarGuardas412(g);
		_grupos412.Clear();
		_ofertasDeCarta412.Clear();
	}

	private void MenuAventura412(ServerPlayer p, string aba, string acao, string texto, Tela412 t)
	{
		if (p.Assinatura.Length == 0 || !EhJogador(p)) return;
		var v = ViajanteDe412(p);
		if (p.Ficha.dead || p.Deitado || EstaFundido(p.Id) || p.PersonagemConsumido)
		{
			t.Linha("Volte de pé, no seu corpo, para seguir a aventura.");
			return;
		}

		if (aba == "campanha") { Campanha412(p, v, acao, t); return; }
		if (GrupoDe412(p) is { } grupo)
		{
			MenuGrupo412(p, grupo, acao, texto, t);
			return;
		}
		if (Atlas.Eh(p.Zone))
		{
			VoltarDaAventura412(p);
			t.Linha("A passagem se fechou. Você voltou ao ponto de partida.");
			return;
		}
		if (aba == "expedicao")
		{
			if (acao.StartsWith("carta.", StringComparison.Ordinal))
			{
				Cartografia412(p, v, acao, texto, t);
				return;
			}
			t.Botao("carta.ver", "Descobertas e comércio de coordenadas");
			Expedicoes412(p, v, acao, t);
		}
		else if (aba == "raid") Incursao412(p, acao, t);
	}

	private bool PodePartir412(ServerPlayer p, bool espaco)
	{
		if (p.Assinatura.Length == 0 || !EhJogador(p) || p.Deitado || p.Ficha.dead || p.PersonagemConsumido || EstaFundido(p.Id)) return false;
		if (espaco ? !Espaco.EhEspaco(p.Zone) : ChaveDePlaneta.Da(p.Zone) == null || ZonaMorta(p.Zone)) return false;
		if (p.AgarradoPorId != 0 || p.AgarrandoId != 0 || (espaco ? PilotaNaveGrande(p.Id) : EstaPilotando(p.Id))
			|| p.Combate.EmBrigaComAlguem || PosseDoTuffleDe(p.Id) != null)
			return false;
		return PorQueNaoSaiDaqui(p).Length == 0;
	}

	private void EntrarNaAventura412(ServerPlayer p, Grupo412 g)
	{
		var v = ViajanteDe412(p);
		var nave = NaveDoPiloto(p);
		v.Origem = new VoltaDeAventura412
		{
			Tipo = p.Zone.Kind, Lugar = p.Zone.Name, Seed = p.Zone.Seed, X = p.Pos.X, Y = p.Pos.Y, Instancia = g.Id,
			Voo = p.Voando && nave == null, Casulo = nave?.Id ?? 0,
		};
		SalvarMundo412();
		if (nave != null) Desembarcar(p, nave);
		MoveToZone(p.Id, g.Zona, Atlas.Entrada + new Vec2(g.Membros.ToList().IndexOf(p.Assinatura) * 32, 0));
	}

	private void VoltarDaAventura412(ServerPlayer p)
	{
		if (!Atlas.Eh(p.Zone) || p.Ficha.dead) return;
		var v = ViajanteDe412(p);
		VoltaDeAventura412? o = v.Origem;
		if (o == null || o.Instancia != p.Zone.Seed) { MandarProBerco(p); return; }
		ZoneKey destino = new(o.Tipo, o.Lugar, o.Seed);
		Vec2 pos = new(o.X, o.Y);
		if (ZonaMorta(destino)) MandarProBerco(p);
		else if (Espaco.EhEspaco(destino))
		{
			MoveToZone(p.Id, destino, pos);
			if (o.Casulo != 0 && NavePerto(p)?.Id == o.Casulo) UsarNave(p);
			if (o.Voo && !p.Deitado) LigarOVooDaChegada(p);
		}
		else if (MapaDaZonaOuCatalogo(destino) is { } mapa) MoveToZone(p.Id, destino, mapa.PontoLivrePerto(pos));
		else if (ChegadaDoPasse(destino) is { } chegada) MoveToZone(p.Id, chegada.Zona, chegada.Pos);
		else MandarProBerco(p);
		Persistir(p);
	}

	private void TickAventura412(long agora)
	{
		foreach (Grupo412 g in _grupos412.Values.ToArray()) PulsoDoGrupo412(g, agora);
		foreach (var p in Jogadores.Where(p => Atlas.Eh(p.Zone) && !p.Ficha.dead).ToList())
			if (GrupoDe412(p) == null) VoltarDaAventura412(p);
		foreach (var (sig, oferta) in _ofertasDeCarta412.ToArray())
			if (agora >= oferta.Ate || !_players.ContainsKey(oferta.Dono)) _ofertasDeCarta412.Remove(sig);
	}

	// (2026-12-16, o pedido 412) A queda marca somente o id que faltava. O pulso, fora do laco de golpes, troca os corpos.
	private void BaixaAventura412(ServerPlayer p, ServerPlayer alvo)
	{
		if (p.Assinatura.Length == 0 || !EhJogador(p) || !p.Zone.Equals(alvo.Zone) || alvo.Papel == null) return;
		if (GrupoDe412(p) is { } g && g.Zona.Equals(p.Zone) && g.Pendentes.Remove(alvo.Id))
			g.Autores.Add(p.Assinatura);
		BaixaDaCampanha412(p, alvo);
	}

	private sealed record OfertaDeCarta412(ulong Id, int Dono, string Chave, int Valor, long Ate);
	private readonly Dictionary<string, OfertaDeCarta412> _ofertasDeCarta412 = [];

	private static bool Publica412(ZoneKey z) =>
		z.Kind == ZoneKey.KindProcedural && !Espaco.EhEspaco(z) && z.Name != Sistemas.NomeDeVampa && z.Name != Yardrat.Nome;

	private void NoticiaDeDescoberta412(ServerPlayer p, NomeDePlaneta n)
	{
		if (!Publica412(p.Zone) || BatismosSoNaMemoriaDeTeste) return;
		n.DescobertoEm = NowMs();
		Noticiar(TipoDeNoticia.Geral, $"{p.NomeVisto} fez o primeiro pouso em {n.Original}.", "pouso-" + n.Chave);
	}

	private static bool PodeComprarCarta412(string comprador, string dono, Viajante412 v, OfertaDeCarta412 oferta, long agora) =>
		comprador != dono && oferta.Ate > agora && !v.Cartas.Contains(oferta.Chave) && oferta.Valor is > 0 and <= 1000000;

	private void Cartografia412(ServerPlayer p, Viajante412 v, string acao, string texto, Tela412 t)
	{
		long agora = NowMs();
		string sig = p.Assinatura;
		if (acao == "carta.retirar") _ofertasDeCarta412.Remove(sig);
		if (Publica412(p.Zone) && ChaveDePlaneta.Da(p.Zone) is { } atual && CorpoGerado.DaZona(SeedDoUniverso, p.Zone) is { } corpo)
		{
			t.Linha($"Órbita atual em X {corpo.Corpo.Pos.X:0} e Y {corpo.Corpo.Pos.Y:0}.");
			t.Botao("carta.vender", "Oferecer as coordenadas deste planeta", "Preço em Zeni de 1 a 1000000");
			if (acao == "carta.vender")
			{
				if (int.TryParse(texto, out int valor) && valor is > 0 and <= 1000000 && !ZonaMorta(p.Zone))
				{
					_ofertasDeCarta412[sig] = new(++_m412.Aventuras.Sequencia, p.Id, atual.Texto, valor, agora + 600000);
					v.Cartas.Add(atual.Texto);
					SalvarMundo412();
				}
				else t.Linha("Informe um valor inteiro entre 1 e 1000000 Zeni.");
			}
		}
		else t.Linha("Pouse num planeta gerado para colocar as coordenadas à venda por dez minutos.");
		t.Linha("Cartas de navegação à venda");
		foreach (var (quem, o) in _ofertasDeCarta412)
		{
			if (!_players.TryGetValue(o.Dono, out ServerPlayer? vendedor) || vendedor.Assinatura != quem || agora >= o.Ate) continue;
			if (_batismos.De(o.Chave) is not { } nome) continue;
			ZoneKey z = ChaveDePlaneta.ZonaDe(o.Chave, nome.Original);
			if (!Publica412(z) || ZonaMorta(z) || CorpoGerado.DaZona(SeedDoUniverso, z) == null) continue;
			if (quem == sig)
			{
				t.Botao("carta.retirar", $"Retirar oferta de {NomeDoMundo(z)} por {o.Valor} Zeni");
				continue;
			}
			if (!PodeComprarCarta412(sig, quem, v, o, agora)) continue;
			string comprar = $"carta.comprar.{o.Id}";
			if (acao == comprar && (EstaFundido(vendedor.Id) || vendedor.PersonagemConsumido || vendedor.CorpoDaPosse != null || p.CorpoDaPosse != null))
			{ t.Linha("Ambos precisam estar no próprio corpo para negociar."); continue; }
			// (2026-12-17, o pedido 426) Sem saldo a oferta continua na lista. Somente a compra confirmada paga o vendedor.
			if (acao != comprar || !Cobrar(p, o.Valor, Moeda.Zeni))
			{
				if (acao == comprar) t.FaltaZeni426(o.Valor, p.Ficha.Zeni);
				t.Cobrar426(comprar, $"Comprar rota de {NomeDoMundo(z)} de {vendedor.NomeVisto} por {o.Valor} Zeni", o.Valor);
				continue;
			}
			v.Cartas.Add(o.Chave);
			vendedor.Ficha.Zeni += o.Valor;
			MandarCarteira(vendedor);
			SalvarMundo412();
			Persistir(p);
			Persistir(vendedor);
			Avisar(vendedor, $"{p.NomeVisto} pagou {o.Valor} Zeni pelas coordenadas de {NomeDoMundo(z)}.");
		}
		t.Linha("Suas cartas de navegação");
		foreach (string chave in v.Cartas.Reverse())
		{
			if (_batismos.De(chave) is not { } n) continue;
			ZoneKey z = ChaveDePlaneta.ZonaDe(chave, n.Original);
			if (!Publica412(z) || ZonaMorta(z) || CorpoGerado.DaZona(SeedDoUniverso, z) is not { } a) continue;
			t.Linha($"{NomeDoMundo(z)} • X {a.Corpo.Pos.X:0} • Y {a.Corpo.Pos.Y:0}");
			if (Espaco.EhEspaco(p.Zone)) t.Marca(a.Corpo.Pos, NomeDoMundo(z));
		}

		t.Linha("Histórico das primeiras descobertas");
		foreach (var (indice, nome) in _m412.Aventuras.Descobridores) t.Linha($"{Atlas.Nome(indice)} • descoberta de {nome}");
		foreach (var n in _batismos.Todos.Where(n => n.Descobridor.Length != 0).OrderByDescending(n => n.DescobertoEm))
		{
			var z = ChaveDePlaneta.ZonaDe(n.Chave, n.Original);
			if (Publica412(z)) t.Linha($"{NomeDoMundo(z)} • descoberta de {n.Descobridor}");
		}
		t.Botao("voltar", "Voltar às expedições");
	}
}
