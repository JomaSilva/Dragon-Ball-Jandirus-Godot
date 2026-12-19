using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using System.Text.Json;

namespace Jandirus.Server;

// (2026-12-16, o pedido 412) Cada praca tem seu registro. A loja ocupa uma sala da galeria e nunca uma casa do mapa.
public sealed partial class GameServer
{
	public sealed class DadosCidade412
	{
		public LivroUrbano412 Livro = new();
		public ReciboUrbano412? Pendente;
	}

	public sealed class LivroUrbano412
	{
		public Dictionary<string, Municipio412> Municipios = [];
		public Dictionary<string, MissaoUrbana412> Missoes = [];
		public Dictionary<string, Frete412> Fretes = [];
		public long Numero;
	}

	public sealed class ReciboUrbano412
	{
		public string Conta = "", Codigo = "";
		public int Slot;
		public long Nascimento;
		public LivroUrbano412 Antes = new();
	}

	public sealed class Municipio412
	{
		public int Populacao = 250, Seguranca = 60, Tecnologia = 35, Prosperidade = 50;
		public int Danos, Fundo;
		public string Prefeito = "", Nome = "";
		public long Mandato;
		public Dictionary<string, int> Contribuicoes = [];
		public Dictionary<string, int> Acordos = [];
		public Dictionary<string, Sala412> Salas = [];
		public List<Oferta412> Quadro = [];
	}

	public sealed class Sala412
	{
		public int Numero;
		public long Ate, Turno;
		public string Nome = "";
	}

	public sealed class Oferta412
	{
		public long Numero;
		public string Dono = "", Nome = "";
		public bool Loja, Entregue;
		public Lote412 Premio, Pedido;
	}

	public sealed class Frete412
	{
		public string Origem = "", Destino = "";
		public int Nave;
		public long Casco;
		public bool Chegou;
	}

	public sealed class MissaoUrbana412
	{
		public string Origem = "", Grau = "", Destino = "";
		public int Etapa;
		public long Ate;
	}

	public readonly record struct Lote412(string Tipo, int Quantidade);
	private sealed record Praca412(string Chave, ZoneKey Zona, CidadeProcedural Planta, int Indice)
	{
		public Vec2 Ponto(int dx = 0, int dy = 0) =>
			new((Planta.CentroX + dx + .5f) * Tile412, (Planta.CentroY + dy + .5f) * Tile412);
		public Vec2 Balcao(int sala) => Ponto((sala - 1) % 4 * 2 - 3, sala > 4 ? 5 : -4);
		public string Nome => $"{PlanetaComercial412(Zona.Name)} #{Indice + 1}";
	}

	private const float Tile412 = ZoneCollision.TileSize;
	private const long HoraUrbana412 = 3_600_000;
	private static readonly JsonSerializerOptions JsonUrbano412 = new() { IncludeFields = true };
	private static readonly Praca412[] Pracas412 = new[] { "Earth", "Vegeta", "Icer", "Arlia", "Makyo_Star" }
		.SelectMany(nome => Bairros.De(nome).Select((b, i) => new Praca412($"{nome}/{i}", ZoneKey.Premade(nome), b, i))).ToArray();
	private LivroUrbano412 Registro412 => _m412.Cidades.Livro;
	private static Praca412? MaisPerto412(ZoneKey z, Vec2 p) =>
		Pracas412.Where(q => q.Zona.Equals(z)).MinBy(q => (q.Ponto() - p).LengthSquared);
	private static bool NaPraca412(ServerPlayer p, Praca412 q) => p.Zone.Equals(q.Zona) && (q.Ponto() - p.Pos).Length <= 6 * Tile412;
	private static Municipio412 AbrirPraca412(LivroUrbano412 livro, Praca412 q)
	{
		if (livro.Municipios.TryGetValue(q.Chave, out var m)) return m;
		return livro.Municipios[q.Chave] = new() { Populacao = q.Planta.Casas.Count * 5 };
	}

	// (2026-12-16, o pedido 412) O livro novo e a copia antiga ficam juntos ate o recibo entrar na conta pelo mesmo save da mochila.
	// (2026-12-16, o pedido 412) Uma queda antes da troca conserva o estoque antigo. Depois da troca, o recibo confirma a entrega uma unica vez.
	private static void ResolverRecibo412(DadosCidade412 d, CharacterSave? s)
	{
		if (d.Pendente is not { } r) return;
		if (s != null && s.CriadoEm == r.Nascimento && s.ReciboCidade412 != r.Codigo) d.Livro = r.Antes;
		d.Pendente = null;
	}

	private bool CidadePronta412()
	{
		if (!GarantirMundo412()) return false;
		if (_m412.Cidades.Pendente is not { } r) return true;
		if (_store == null || r.Slot < 0 || r.Slot >= AccountStore.Slots) return false;
		if (_store.Abrir(r.Conta, out var conta, out _) == AccountStore.Leitura.Ilegivel) return false;
		ResolverRecibo412(_m412.Cidades, conta?.Slots[r.Slot]);
		return true;
	}

	private bool Negociar412(ServerPlayer p, Func<bool> executar)
	{
		if (p.Peer == null || !_contas.TryGetValue(p.Peer, out var conta) || _store == null || _limpezaEmCurso
			|| p.Slot < 0 || p.Slot >= conta.Slots.Length || p.PersonagemConsumido || EstaFundido(p.Id) || p.CorpoDaPosse != null
			|| conta.Slots[p.Slot] is not { } salvo || salvo.CriadoEm != p.CriadoEm || p.Assinatura.Length == 0) return false;
		if (!CidadePronta412()) return false;
		var d = _m412.Cidades;
		var anterior = d.Livro;
		var f = p.Ficha;
		var saldo = (f.Zeni, f.Recursos, f.stamina, f.techskill, f.techXp, p.ReciboCidade412);
		var partes = p.Combate.Corpo.Partes.Select(x => (Parte: x, x.Vida)).ToArray();
		var pilhas = p.Mochila.Pilhas;
		bool gravou = false, preparou = false;
		try
		{
			d.Livro = JsonSerializer.Deserialize<LivroUrbano412>(JsonSerializer.SerializeToUtf8Bytes(anterior, JsonUrbano412), JsonUrbano412)!;
			p.Mochila.Pilhas = [.. pilhas];
			if (!executar()) return false;
			p.ReciboCidade412 = Guid.NewGuid().ToString("N");
			d.Pendente = new() { Conta = p.Conta, Slot = p.Slot, Nascimento = p.CriadoEm, Codigo = p.ReciboCidade412, Antes = anterior };
			if (!SalvarMundo412()) return false;
			preparou = true;
			Persistir(p, conta);
			gravou = conta.Slots[p.Slot]?.ReciboCidade412 == p.ReciboCidade412;
			return gravou;
		}
		catch (Exception ex)
		{
			Godot.GD.PushWarning($"[cidade] {ex.Message}");
			return false;
		}
		finally
		{
			d.Pendente = null;
			if (!gravou)
			{
				d.Livro = anterior;
				p.Mochila.Pilhas = pilhas;
				(f.Zeni, f.Recursos, f.stamina, f.techskill, f.techXp, p.ReciboCidade412) = saldo;
				foreach (var (parte, vida) in partes) parte.Vida = vida;
				p.Combate.SincronizarVida();
				conta.Slots[p.Slot] = salvo;
			}
			// (2026-12-16, o pedido 412) Fechar o diario antes que outros sistemas salvem a conta. Se o disco falhar, o recibo arbitra no boot.
			if (preparou) SalvarMundo412();
		}
	}

	// (2026-12-16, o pedido 412) So mercadoria fungivel. Nunca aceitar equipamento com estado, esferas, chaves ou ids vindos do cliente.
	private static readonly string[] Bens412 =
	[
		"Zeni", "Recursos", CatalogoDeItens.Maca, CatalogoDeItens.Carne, CatalogoDeItens.Peixe, CatalogoDeItens.Truta,
		CatalogoDeItens.Salmao, CatalogoDeItens.SementeDeMaca, CatalogoDeItens.Bandagem, CatalogoDeItens.KitMedico, CatalogoDeItens.Senzu
	];

	private static string PlanetaComercial412(string nome) => nome switch { "Earth" => "Terra", "Makyo_Star" => "Makyo", _ => nome };
	private static string Bem412(string id) => CatalogoDeItens.Get(id)?.Nome ?? id;
	private static string Mostrar412(Lote412 lote) => $"lote de {lote.Quantidade} × {Bem412(lote.Tipo)}";
	private static bool LoteValido412(Lote412 lote)
	{
		int i = Array.IndexOf(Bens412, lote.Tipo);
		return i >= 0 && lote.Quantidade >= 1 && lote.Quantidade <= (i < 2 ? 1_000_000 : 100);
	}

	private static bool MoverLote412(ServerPlayer p, Lote412 lote, bool entrada, Tela412? tela = null)
	{
		if (!LoteValido412(lote)) return false;
		var (id, n) = lote;
		if (id is "Zeni" or "Recursos")
		{
			ref double atual = ref (id == "Zeni" ? ref p.Ficha.Zeni : ref p.Ficha.Recursos);
			if (!double.IsFinite(atual) || atual < 0 || atual > 4e15) return false;
			// (2026-12-17, o pedido 426) So um debito recusado por falta de Zeni gera o aviso, inclusive na simulacao da troca.
			if (!entrada && atual < n)
			{
				if (id == "Zeni") tela?.FaltaZeni426(n, atual);
				return false;
			}
			atual += entrada ? n : -n;
			return true;
		}
		if (CatalogoDeItens.Get(id) == null) return false;
		long tem = p.Mochila.Pilhas.Where(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Sum(s => (long)s.Quantidade);
		if (tem < 0 || tem + n > int.MaxValue) return false;
		if (!entrada) return tem >= n && p.Mochila.Tirar(id, n) == n;
		var copia = new Inventario { Pilhas = [.. p.Mochila.Pilhas] };
		if (copia.Guardar(id, n) != 0) return false;
		p.Mochila.Pilhas = copia.Pilhas;
		return true;
	}

	private static bool Publicar412(LivroUrbano412 livro, Municipio412 m, ServerPlayer p, string texto, bool loja, Tela412? tela = null)
	{
		string[] partes = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (partes.Length != 4 || partes.Any(s => !int.TryParse(s, out _)) || m.Quadro.Count >= 40) return false;
		int[] v = Array.ConvertAll(partes, int.Parse);
		if ((uint)v[0] >= Bens412.Length || (uint)v[2] >= Bens412.Length || v[0] == v[2] || (loja && (v[0] < 2 || v[2] != 0))) return false;
		Lote412 premio = new(Bens412[v[0]], v[1]), pedido = new(Bens412[v[2]], v[3]);
		if (!LoteValido412(pedido) || m.Quadro.Count(x => x.Dono == p.Assinatura) >= 6 || !MoverLote412(p, premio, false, tela)) return false;
		m.Quadro.Add(new() { Dono = p.Assinatura, Nome = p.Name, Numero = ++livro.Numero, Premio = premio, Pedido = pedido, Loja = loja });
		return true;
	}

	private static bool Liquidar412(Municipio412 m, ServerPlayer p, long numero, bool loja, bool sacar, bool aberta, Tela412? tela = null)
	{
		var o = m.Quadro.Find(x => x.Numero == numero && x.Loja == loja);
		if (o == null) return false;
		if (sacar)
		{
			if (o.Dono != p.Assinatura || !MoverLote412(p, o.Entregue ? o.Pedido : o.Premio, true)) return false;
			return m.Quadro.Remove(o);
		}
		if (o.Entregue || o.Dono == p.Assinatura || (o.Loja && !aberta)) return false;
		var simulacao = new ServerPlayer
		{
			Mochila = new() { Pilhas = [.. p.Mochila.Pilhas] },
			Ficha = new() { Zeni = p.Ficha.Zeni, Recursos = p.Ficha.Recursos }
		};
		if (!MoverLote412(simulacao, o.Pedido, false, tela) || !MoverLote412(simulacao, o.Premio, true)) return false;
		(p.Ficha.Zeni, p.Ficha.Recursos, p.Mochila.Pilhas) = (simulacao.Ficha.Zeni, simulacao.Ficha.Recursos, simulacao.Mochila.Pilhas);
		o.Entregue = true;
		m.Prosperidade = Math.Min(100, m.Prosperidade + 1);
		return true;
	}

	private const int PrecoSala426 = 12_000, Aluguel426 = 500, Atendente426 = 100;

	private static bool NovaSala412(Municipio412 m, ServerPlayer p, bool aluguel, long agora, Tela412? tela = null)
	{
		if (m.Salas.ContainsKey(p.Assinatura) || m.Salas.Count >= 8) return false;
		int n = Enumerable.Range(1, 8).First(i => !m.Salas.Values.Any(s => s.Numero == i));
		if (!MoverLote412(p, new("Zeni", aluguel ? Aluguel426 : PrecoSala426), false, tela)) return false;
		m.Salas[p.Assinatura] = new() { Numero = n, Nome = p.Name, Ate = aluguel ? agora + 24 * HoraUrbana412 : 0 };
		return true;
	}

	private static void Vencer412(Municipio412 m, long agora)
	{
		if (m.Mandato <= agora) { m.Prefeito = ""; m.Nome = ""; }
		foreach (var (dono, s) in m.Salas.ToArray())
			if (s.Ate != 0 && agora >= s.Ate) m.Salas.Remove(dono);
	}

	private static bool Candidatar412(Municipio412 m, ServerPlayer p, long agora)
	{
		if (m.Prefeito.Length != 0 || m.Contribuicoes.GetValueOrDefault(p.Assinatura) < 3) return false;
		m.Prefeito = p.Assinatura;
		m.Nome = p.Name;
		m.Mandato = agora + 24 * HoraUrbana412;
		m.Contribuicoes[p.Assinatura] -= 3;
		return true;
	}

	private static bool Investir412(Municipio412 m, string dono, string area)
	{
		if (m.Fundo < 100 || dono.Length == 0 || dono != m.Prefeito) return false;
		switch (area)
		{
			case "guarda" when m.Seguranca < 100: m.Seguranca = Math.Min(100, m.Seguranca + 10); break;
			case "ciencia" when m.Tecnologia < 100: m.Tecnologia = Math.Min(100, m.Tecnologia + 10); break;
			case "lar" when m.Populacao < 1000: m.Populacao = Math.Min(1000, m.Populacao + 50); break;
			default: return false;
		}
		m.Fundo -= 100;
		return true;
	}
}
