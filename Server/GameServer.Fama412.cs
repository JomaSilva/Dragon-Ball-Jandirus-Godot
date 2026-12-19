using Jandirus.Core.Npc;
using Jandirus.Core.Races;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;
using System.Security.Cryptography;
using System.Text;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) O album e o figurino pertencem ao personagem deste mundo. A lembranca nao serializa essa ficha.
	public sealed class Fama412
	{
		public string Faccao = "", Arqui = "", Origem = "";
		public string RacaArqui = "", GeneroArqui = "";
		public Jandirus.Core.Appearance.Appearance VisualArqui = new();
		public int Grau, Vingancas, Tregua;
		public double Poder;
		public long Volta;
		public bool Perdoar;
		public int Colecao, EmUso;
		public HashSet<string> Especies = [];
		public HashSet<string> Criaturas = [];
		public ulong ZonaDoTrofeu;
		public int X, Y;
		public string Base = "";
	}

	public sealed class Lembranca412
	{
		public string Titular = "";
		public long Mundo, ReservadoEm, Personagem;
		public int Peca;
	}

	private readonly Dictionary<int, (string Nome, long Ate)> _gestos412 = [];
	private static readonly (int Bit, string Nome, string Origem)[] Mostruario412 =
	[
		(1, "Traje de mensageiro", "Cumprir uma missão da guilda"),
		(2, "Capa de explorador", "Vencer uma incursão em grupo"),
		(4, "Cicatriz de batalha", "Concluir a campanha ou superar o arqui-inimigo"),
		(8, "Postura do mestre", "Dominar uma escola de luta"),
		(16, "Entrada de campeão", "Vencer um torneio"),
		(32, "Brilho de carga", "Vencer uma invasão planetária"),
		(64, "Título de Guarda das rotas", "Vencer uma disputa pela cidade ou derrotar o eco"),
		(128, "Troféu da cidade", "Reconstruir a cidade ou entregar um frete"),
		(256, "Pintura de nave", "Completar uma expedição"),
		(512, "Poses e saudações", "Conter um desastre ou dominar uma escola de luta")
	];

	private static int PecaDaVitoria412(string categoria) => categoria switch
	{
		"contratos" => 1, "raid" => 2, "campanha" or "arqui" => 4, "dojo" => 8 | 512, "campeao" => 16,
		"invasao" => 32, "organizacao" or "eco" => 64, "cidade" => 128, "expedicao" => 256, "desastre" => 512, _ => 0
	};

	private Fama412 FamaDe412(ServerPlayer p)
	{
		string sig = p.Assinatura;
		if (sig.Length == 0 || !GarantirMundo412()) return new();
		if (!_m412.Pessoas.TryGetValue(sig, out var fama)) _m412.Pessoas[sig] = fama = new();
		return fama;
	}

	private static int Desbloquear412(Fama412 fama, int pecas)
	{
		int novas = pecas & 1023 & ~fama.Colecao;
		fama.Colecao |= novas;
		return novas;
	}

	private void Premiar412(ServerPlayer p, string categoria)
	{
		if (!GarantirMundo412() || p.Assinatura.Length == 0 || p.PersonagemConsumido) return;
		if (categoria == "raid") VitoriaCidade412(p, categoria);
		int novas = Desbloquear412(FamaDe412(p), PecaDaVitoria412(categoria));
		if (novas == 0) return;
		foreach (var x in Mostruario412)
			if ((novas & x.Bit) != 0) Avisar(p, $"Nova peça na coleção · {x.Nome}");
		_alterado412 = true;
	}

	private static bool TemPeca412(Fama412 fama, int bit) =>
		Mostruario412.Any(x => x.Bit == bit) && (fama.Colecao & bit) == bit;

	private static bool AlternarPeca412(Fama412 fama, int bit)
	{
		if (!TemPeca412(fama, bit)) return false;
		fama.EmUso ^= bit;
		return true;
	}

	// (2026-12-16, o pedido 412) O wipe apaga ate as contas. Recriar o nome nao prova a posse. O codigo vai apenas ao painel privado.
	private static string ResumoFama412(string texto) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));
	private static string Titular412(ServerPlayer p) => ResumoFama412(p.Conta.ToUpperInvariant() + "/" + p.Slot);

	private static bool MontarReserva412(Dictionary<string, Lembranca412> cofre, ServerPlayer p, Fama412 f, int bit, long inicio, string codigo)
	{
		if (!TemPeca412(f, bit) || inicio <= 0 || p.Slot < 0 || p.Conta.Length == 0 || codigo.Length != 24) return false;
		string titular = Titular412(p);
		foreach (var par in cofre.Where(x => x.Value.Titular == titular && x.Value.Mundo == inicio).ToArray()) cofre.Remove(par.Key);
		cofre[ResumoFama412(codigo)] = new() { Titular = titular, Mundo = inicio, Peca = bit };
		return true;
	}

	// (2026-12-16, o pedido 412) Se o processo cair entre as duas gravacoes, so o mesmo personagem conclui a entrega pendente.
	private static int LerReserva412(Dictionary<string, Lembranca412> cofre, ServerPlayer p, long inicio, string codigo)
	{
		if (codigo.Length != 24 || !cofre.TryGetValue(ResumoFama412(codigo), out var r) || r.Mundo >= inicio
			|| (r.ReservadoEm != 0 && (r.ReservadoEm != inicio || r.Personagem != p.CriadoEm))
			|| r.Titular != Titular412(p) || !Mostruario412.Any(x => x.Bit == r.Peca)) return 0;
		return r.Peca;
	}

	private string ReservarFama412(ServerPlayer p, Fama412 f, int bit)
	{
		string codigo = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
		var copia = new Dictionary<string, Lembranca412>(_legado412);
		if (!MontarReserva412(copia, p, f, bit, _m412.Inicio, codigo) || !Gravar412(ArquivoLegado412, copia)) return "";
		_legado412 = copia;
		return codigo;
	}

	private void ResgatarFama412(ServerPlayer p, Fama412 f, string texto, Tela412 t)
	{
		string codigo = texto.Trim().ToUpperInvariant();
		int bit = LerReserva412(_legado412, p, _m412.Inicio, codigo);
		if (bit == 0) { t.Linha("Confira o código, a conta e a vaga. Só vale após o wipe."); return; }
		string chave = ResumoFama412(codigo);
		var reserva = _legado412[chave];
		if (reserva.ReservadoEm == 0)
		{
			reserva.ReservadoEm = _m412.Inicio;
			reserva.Personagem = p.CriadoEm;
			if (!Gravar412(ArquivoLegado412, _legado412))
			{
				reserva.ReservadoEm = reserva.Personagem = 0;
				t.Linha("Falha ao gravar. Seu código continua válido.");
				return;
			}
		}
		int anterior = f.Colecao;
		Desbloquear412(f, bit);
		if (!SalvarMundo412()) { f.Colecao = anterior; t.Linha("Falha ao gravar. Seu código continua válido."); return; }
		var copia = new Dictionary<string, Lembranca412>(_legado412);
		copia.Remove(chave);
		if (Gravar412(ArquivoLegado412, copia)) _legado412 = copia;
		else t.Linha("A peça foi salva. Não foi possível dar baixa no código.");
		t.Linha($"Lembrança recuperada · {Mostruario412.First(x => x.Bit == bit).Nome}");
	}

	private static bool Descobrir412(Fama412 fama, bool animal, string nome)
	{
		var album = animal ? fama.Criaturas : fama.Especies;
		return nome.Length is > 0 and <= 80 && album.Count < 200 && album.Add(nome);
	}

	private bool PorTrofeu412(ServerPlayer p, Fama412 fama)
	{
		if (!TemPeca412(fama, 128) || !Espaco.EhPlaneta(p.Zone) || ZonaMorta(p.Zone)) return false;
		var (x, y) = CatalogoDeObras.Celula(p.Pos.X, p.Pos.Y);
		if (BlocoEm(p.Zone, x, y) is not { } bloco || !EDonoDoBloco(bloco, p)) return false;
		fama.ZonaDoTrofeu = p.Zone.Hash;
		fama.Base = ResumoFama412(bloco.DonoConta.ToUpperInvariant());
		(fama.X, fama.Y) = (x, y);
		fama.EmUso |= 128;
		return true;
	}

	private static bool PertoDaColecao412(Vec2 de, Vec2 ate, ZoneCollision? mapa) =>
		(de - ate).Length <= 14 * ZoneCollision.TileSize && (mapa == null || !mapa.PathBlocked(de, ate));

	// (2026-12-16, o pedido 412) O album so ve os NPCs proximos. Um disfarce, a invisibilidade e a parede tambem escondem os enfeites.
	private void VestirFama412(ServerPlayer observador, Vestes412 v, long agora)
	{
		if (!GarantirMundo412() || observador.Assinatura.Length == 0) return;
		var meu = FamaDe412(observador);
		var mapa = MapaDaVista(observador.Zone);
		foreach (var p in ZoneList(observador.Zone.Hash))
		{
			if (!p.Zone.Equals(observador.Zone) || EstaOculto(p.Id) || DisfarceDe(p) != null || p.NomeDeFusao.Length != 0
				|| (p != observador && !PertoDaColecao412(observador.Pos, p.Pos, mapa))) continue;
			if (p.Peer == null)
			{
				if (p.Papel?.Molde is not { } molde || p.Ficha.dead || p.DonoDoClone != 0) continue;
				bool animal = molde.Tipo == TipoDeNpc.Animal;
				string nome = animal ? molde.Nome : NomeDaRaca.Bonito(p.Race);
				if (Descobrir412(meu, animal, nome)) _alterado412 = true;
				continue;
			}
			if (!_m412.Pessoas.TryGetValue(p.Assinatura, out var outra)) continue;
			int ativos = outra.EmUso & outra.Colecao & 1023;
			if (ativos == 0) continue;
			string gesto = (ativos & 512) != 0 && _gestos412.TryGetValue(p.Id, out var g) && g.Ate > agora ? g.Nome : "";
			v.Pessoas.Add((p.Id, ativos, (ativos & 64) == 0 ? "" : "Guarda das rotas", gesto));
		}
		foreach (var f in _m412.Pessoas.Values)
		{
			if ((f.EmUso & f.Colecao & 128) == 0 || f.Base.Length == 0 || f.ZonaDoTrofeu != observador.Zone.Hash) continue;
			var pos = new Vec2((f.X + .5f) * ZoneCollision.TileSize, (f.Y + .5f) * ZoneCollision.TileSize);
			if (PertoDaColecao412(observador.Pos, pos, mapa) && BlocoEm(observador.Zone, f.X, f.Y) is { } bloco
				&& ResumoFama412(bloco.DonoConta.ToUpperInvariant()) == f.Base) v.Pontos.Add((pos, "Troféu da cidade", 30));
		}
	}

	private void MenuFama412(ServerPlayer p, string acao, string texto, Tela412 t)
	{
		var f = FamaDe412(p);
		if (acao == "especies" || acao == "criaturas")
		{
			t.Botao("album", "Voltar à coleção");
			var album = acao == "especies" ? f.Especies : f.Criaturas;
			if (album.Count == 0) t.Linha("Chegue perto de um habitante ou animal para registrá-lo.");
			foreach (string nome in album.Order()) t.Linha(nome);
			return;
		}
		if (acao == "resgatar") ResgatarFama412(p, f, texto, t);
		if (acao == "trofeu" && !PorTrofeu412(p, f)) t.Linha("Fique sobre um piso da sua base para posicionar o troféu.");
		if (acao is "pose" or "saudar" && TemPeca412(f, 512))
		{
			f.EmUso |= 512;
			_gestos412[p.Id] = (acao == "pose" ? "Postura de vitória" : "Saudação", NowMs() + 4000);
		}
		string? codigo = null;
		var entrada = acao.Split(':');
		if (entrada.Length == 2 && int.TryParse(entrada[1], out int bit))
		{
			if (entrada[0] == "vestir") AlternarPeca412(f, bit);
			if (entrada[0] == "guardar") codigo = ReservarFama412(p, f, bit);
		}
		if (acao == "lembranca")
		{
			t.Linha("Preserve uma peça por vaga. Outra escolha substitui a reserva deste mundo.");
			t.Linha("Só o visual atravessa o wipe. Guarde o código em segredo para resgatá-lo no próximo mundo.");
			t.Botao("resgatar", "Resgatar peça de outro mundo", "Código privado de 24 caracteres");
			foreach (var x in Mostruario412)
				if (TemPeca412(f, x.Bit)) t.Botao($"guardar:{x.Bit}", $"Reservar · {x.Nome}");
			t.Botao("album", "Voltar à coleção");
			return;
		}
		PainelDaColecao412(f, t, codigo);
	}

	// (2026-12-16, o pedido 412) A resposta cabe em uma pagina mesmo quando a peca veio da segunda pagina.
	private static void PainelDaColecao412(Fama412 f, Tela412 t, string? codigo)
	{
		if (codigo != null)
		{
			if (codigo == "") t.Linha("A reserva falhou. A escolha anterior permanece.");
			else
			{
				t.Linha($"Anote seu código privado agora · {codigo}");
				t.Linha("Após o wipe, entre na mesma conta e vaga e use Resgatar. O código não será exibido de novo.");
			}
			t.Botao("album", "Voltar à coleção");
			return;
		}
		t.Botao("especies", $"Espécies encontradas · {f.Especies.Count}");
		t.Botao("criaturas", $"Criaturas encontradas · {f.Criaturas.Count}");
		t.Botao("lembranca", "Guardar ou resgatar uma peça após o wipe");
		if (TemPeca412(f, 128)) t.Botao("trofeu", "Exibir troféu neste piso da base");
		if (TemPeca412(f, 512))
		{
			t.Botao("saudar", "Saudação");
			t.Botao("pose", "Postura de vitória");
		}
		t.Linha("Visuais da coleção · Sem bônus de poder");
		foreach (var x in Mostruario412)
		{
			if (!TemPeca412(f, x.Bit)) t.Linha($"{x.Nome} · {x.Origem}");
			else t.Botao($"vestir:{x.Bit}", (f.EmUso & x.Bit) != 0 ? $"Ocultar · {x.Nome}" : $"Usar visual · {x.Nome}");
		}
	}
}
