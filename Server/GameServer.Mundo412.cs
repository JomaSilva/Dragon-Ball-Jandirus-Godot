using Godot;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using System.Text.Json;
using IO = System.IO;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) O livro pertence ao mundo. A reserva de um cosmetico e separada e nunca leva saldo ou poder.
	private sealed class Livro412
	{
		public DadosCidade412 Cidades = new();
		public DadosCombate412 Combate = new();
		public DadosAventura412 Aventuras = new();
		public Dictionary<string, Fama412> Pessoas = [];
		public Dictionary<ulong, Frente412> Frentes = [];
		public long Inicio;
		public int Serie;
	}
	private Livro412 _m412 = new();
	private Dictionary<string, Lembranca412> _legado412 = [];
	private bool _aberto412, _falhou412, _alterado412;
	private long _proximaGravacao412;
	private const string Arquivo412 = "universo-412.json", ArquivoLegado412 = "lembrancas-412.json";
	private static readonly JsonSerializerOptions Opcoes412 = new() { IncludeFields = true };

	private bool GarantirMundo412()
	{
		if (_store == null || _limpezaEmCurso || _falhou412) return false;
		if (_aberto412) return true;
		try
		{
			T Abrir<T>(string nome) where T : new()
			{
				string caminho = IO.Path.Combine(_store.Pasta, nome);
				if (!IO.File.Exists(caminho)) return new();
				return JsonSerializer.Deserialize<T>(IO.File.ReadAllBytes(caminho), Opcoes412) ?? throw new IO.InvalidDataException(nome);
			}
			_m412 = Abrir<Livro412>(Arquivo412);
			_legado412 = Abrir<Dictionary<string, Lembranca412>>(ArquivoLegado412);
			_aberto412 = true;
			return true;
		}
		catch (Exception e)
		{
			_falhou412 = true;
			GD.PushError($"[mundo412] leitura: {e}");
			return false;
		}
	}

	private bool Gravar412<T>(string arquivo, T dados)
	{
		if (!_aberto412 || _falhou412 || _limpezaEmCurso || _store == null) return false;
		try
		{
			string nome = IO.Path.Combine(_store.Pasta, arquivo);
			IO.File.WriteAllBytes(nome + ".tmp", JsonSerializer.SerializeToUtf8Bytes(dados, Opcoes412));
			IO.File.Move(nome + ".tmp", nome, true);
			return true;
		}
		catch (Exception e)
		{
			GD.PushError($"[mundo412] gravacao: {e}");
			_alterado412 = true;
			return false;
		}
	}

	private void GravarLivroDoMundo412()
	{
		if (GarantirMundo412()) SalvarMundo412();
	}

	private bool SalvarMundo412()
	{
		if (!Gravar412(Arquivo412, _m412)) return false;
		_alterado412 = false;
		_proximaGravacao412 = NowMs() + 60_000;
		return true;
	}

	private void LimparMundo412()
	{
		LimparCidade412();
		LimparCombate412();
		LimparAventura412();
		LimparViagens417();
		_salasLigadas420.Clear();
		LimparCampo417();
		_m412 = new();
		_aberto412 = _falhou412 = _alterado412 = false;
		_corpos412.Clear();
		_caidos412.Clear();
		_paineis412.Clear();
		_ultimaTela412.Clear();
		_fitas412.Clear();
		_gestos412.Clear();
	}

	private void SairMundo412(ServerPlayer p)
	{
		_paineis412.Remove(p.Id);
		_ultimaTela412.Remove(p.Id);
		_fitas412.Remove(p.Id);
		_gestos412.Remove(p.Id);
		_reparos417.Remove(p.Id);
		_rotas417.Remove(p.Id);
		DesligarSalas420(p);
		if (!_aberto412 || _limpezaEmCurso) return;
		SairCombate412(p);
		SairAventura412(p);
		if (_m412.Inicio != 0) SalvarMundo412();
	}

	private void ReciclarMundo412(string sig)
	{
		if (!GarantirMundo412() || _m412.Inicio == 0) return;
		ReciclarCidade412(sig);
		ReciclarCombate412(sig);
		ReciclarAventura412(sig);
		_m412.Pessoas.Remove(sig);
		foreach (var f in _m412.Frentes.Values)
		{
			f.Participantes.Remove(sig);
			f.Cumplices.Remove(sig);
			if (f.Inimigo == sig) f.Inimigo = "";
		}
		SalvarMundo412();
	}

	private void Anunciar412(string texto) => Noticiar(TipoDeNoticia.Geral, texto);

	// (2026-12-16, o pedido 412) So os botoes emitidos para o personagem nesta zona abrem uma acao. Cada recibo e de uso unico.
	private sealed class Tela412
	{
		public string Dono = "";
		public Quadro412 Quadro = new();
		public long Ate;
		public readonly List<string> Acoes = [];
		public void Linha(string texto) => Adicionar("", texto, "", false);
		public void Botao(string acao, string rotulo, string dicaEntrada = "") => Adicionar(acao, rotulo, dicaEntrada, true);

		// (2026-12-17, o pedido 426) O preco acompanha o indice do botao emitido. A compra continua usando o valor real no servidor.
		public void Cobrar426(string acao, string rotulo, double custo, bool recursos = false, string dicaEntrada = "")
		{
			int indice = Acoes.Count;
			Botao(acao, rotulo, dicaEntrada);
			if (Acoes.Count > indice) Quadro.Precos426[indice] = (custo, recursos);
		}

		public void FaltaZeni426(double preco, double saldo)
		{
			if (!double.IsFinite(saldo) || !double.IsFinite(preco) || saldo < 0 || saldo >= preco) return;
			double falta = preco - saldo;
			string Numero(double x) => x.ToString(falta < 0.000001 ? "G" : "#,##0.######", Pt);
			Quadro.Aviso426 = $"Zeni insuficiente. Preço {Numero(preco)} · Saldo {Numero(saldo)} · Faltam {Numero(falta)}.";
		}

		private void Adicionar(string acao, string rotulo, string dica, bool botao)
		{
			if (Acoes.Count >= 240) return;
			Quadro.Linhas.Add((rotulo.Length > 960 ? rotulo[..960] : rotulo, dica, botao));
			Acoes.Add(acao);
		}
		public void Marca(Vec2 pos, string nome)
		{
			if (Quadro.Locais.Count < 48) Quadro.Locais.Add((pos, nome));
		}
		public bool Consumir(string sig, ulong zona, long agora, string[] partes, out string acao, out string texto)
		{
			acao = texto = "";
			if (partes.Length != 3 || agora >= Ate || Dono != sig || Quadro.Zona != zona || !int.TryParse(partes[0], out int n)
				|| n != Quadro.Nonce || !int.TryParse(partes[1], out int i) || i < 0 || i >= Acoes.Count || !Quadro.Linhas[i].Botao) return false;
			texto = partes[2].Trim();
			if (texto.Length > 96 || texto.Any(char.IsControl) || texto.Length > 0 && Quadro.Linhas[i].Dica == "") return false;
			acao = Acoes[i];
			Ate = 0;
			return true;
		}
	}

	private readonly Dictionary<int, Tela412> _paineis412 = [];
	private readonly Dictionary<int, long> _ultimaTela412 = [];
	private int _senha412;

	private void Mundo412(ServerPlayer p, string arg)
	{
		if (p.Peer == null || !EhPessoa(p) || !EhJogador(p) || p.Deitado) return;
		long agora = NowMs();
		if (agora - _ultimaTela412.GetValueOrDefault(p.Id) < 125) return;
		if (!GarantirMundo412()) { Avisar(p, "Não foi possível salvar o mundo. Avise a administração."); return; }
		if (_m412.Inicio == 0) { _m412.Inicio = agora; _alterado412 = true; }
		_ultimaTela412[p.Id] = agora;
		string aba = arg, acao = "", texto = "";
		if (_paineis412.Remove(p.Id, out var antiga) && arg.Contains('|'))
		{
			aba = antiga.Quadro.Aba;
			if (!antiga.Consumir(p.Assinatura, p.Zone.Hash, agora, arg.Split('|', 3), out acao, out texto))
			{
				Avisar(p, "A oferta mudou ou expirou. Confira o painel.");
				acao = texto = "";
			}
		}
		// (2026-12-16, o pedido 417) O livro de sagas continua acessivel durante a meditacao e no alem.
		if (p.Ficha.dead || NaMente(p) || FichaDeVerdade(p) != p.Ficha)
		{
			if (aba != "alem") { aba = "alem"; acao = texto = ""; }
		}
		else if (NaLiga412(p) && aba != "liga") { aba = "liga"; acao = texto = ""; }
		var painel = new Tela412 { Dono = p.Assinatura, Ate = agora + 180_000,
			Quadro = new Quadro412 { Aba = aba, Zona = p.Zone.Hash, Nonce = ++_senha412 } };
		switch (aba)
		{
			case "cidade": case "contratos": MenuCidade412(p, aba, acao, texto, painel); break;
			case "dojo": case "liga": MenuCombate412(p, aba, acao, texto, painel); break;
			case "expedicao": case "campanha": case "raid": MenuAventura412(p, aba, acao, texto, painel); break;
			case "crise": case "faccao": case "rancor": MenuFrente412(p, aba, acao, painel); break;
			case "colecao": MenuFama412(p, acao, texto, painel); break;
			case "alem": case "treino": case "viagem": case "campo": case "oficina": case "mesa":
				Portal417(p, aba, acao, painel, texto);
				break;
			default: return;
		}
		if ((acao != "" || _alterado412) && !SalvarMundo412()) Avisar(p, "Não foi possível salvar o mundo. Avise a administração.");
		// (2026-12-17, o pedido 426) O saldo ja reflete o resultado da transacao. O aviso independe da pagina aberta.
		painel.Quadro.Zeni426 = p.Ficha.Zeni;
		painel.Quadro.Recursos426 = p.Ficha.Recursos;
		if (painel.Quadro.Aviso426.Length != 0) Avisar(p, painel.Quadro.Aviso426);
		painel.Quadro.Zona = p.Zone.Hash;
		_paineis412[p.Id] = painel;
		var w = Protocol.Begin(Protocol.S2C.Mundo412);
		painel.Quadro.Escrever(w);
		p.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	private void TickMundo412()
	{
		if (_limpezaEmCurso || !_players.Values.Any(p => p.Peer != null && EhPessoa(p)) || !GarantirMundo412()) return;
		long agora = NowMs();
		if (_m412.Inicio == 0) { _m412.Inicio = agora; _alterado412 = true; }
		TickFrentes412(agora);
		TickCidade412(agora);
		TickCombate412(agora);
		TickAventura412(agora);
		TickCampo417(agora);
		TickViagens417(agora);
		Vestir412(agora);
		if (agora >= _proximaGravacao412 || _alterado412) SalvarMundo412();
	}

	private void BaixaMundo412(ServerPlayer p, ServerPlayer alvo)
	{
		if (!_aberto412 || p.Peer == null || !EhPessoa(p) || !EhNpcDoMundo(alvo) || _limpezaEmCurso) return;
		BaixaCidade412(p, alvo);
		BaixaCombate412(p, alvo);
		BaixaAventura412(p, alvo);
		BaixaCampo417(p, alvo);
		BaixaFrente412(p, alvo);
	}
}
