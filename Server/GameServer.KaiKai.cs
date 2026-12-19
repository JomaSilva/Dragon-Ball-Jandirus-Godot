using Godot;
using Jandirus.Core.Skills;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// (2026-10-23) O KAI KAI COM A TELA DOS PLANETAS CONHECIDOS. O dono: *"faça o kai kai abrir uma tela com todos os planetas
/// conhecidos por jogadores e ao clicar ele teleporta pra eles no mesmo estilo do IT"*. As decisoes dele e os numeros estao em
/// `Core/Skills/KaiKai.cs`; o registro do verbo continua no lote G11 (`GameServer.Tecnicas.G11.cs`), e a tela e o
/// `Client/TelaDoKaiKai.cs`.
///
/// ============================ O CAMINHO ============================
///   1. O verbo SEM destino (o botao, a tecla, o `Kai_Kai` digitado) passa pela porta do salto de planeta -- quem pode, a recarga
///      e o Ki CHEIO, nessa ordem, como no DM (`kai.dm:114-115`: o `input()` so abre com Ki cheio; desde 2026-10-27, o pedido 135, e o
///      PRECO do salto -- `CustoDoKaiKai`, 10% do Ki de um Kai recem-nascido) -- e manda a LISTA pelo
///      `S2C.DestinosDoKaiKai`: os doze de sempre (`DestinosDoKaiKaiG11`) e os mundos gerados do livro de batismo (o primeiro
///      jogador que pisa num mundo gerado o anota, `AnotarDescoberta`), cada um com o nome de batismo; o destruido fica de fora.
///      O cliente abre a tela ao receber.
///   2. Cada linha da tela manda `Kai_Kai:chave` (o nome da zona, ou `#seed` do mundo gerado). O verbo digitado com destino
///      (`Kai_Kai:Namek`, `Kai_Kai:Terra`, o nome de batismo) continua valendo: chave primeiro, nome depois, e nome repetido
///      recusa (mundo gerado repete nome). O servidor confere tudo de novo: a porta, e que o destino ESTA na lista de agora.
///   3. O salto e NA HORA, sem concentracao: paga (o preco do salto -- era Ki -> 0 --, a recarga, o emote e a carona de 1,5 tile de sempre), pisca na saida
///      (`S2C.TransmissaoPiscar`, o pacote e o desenho do Instant Transmission, mandado a zona), some, chega e pisca na chegada.
///      Os dois atrasos do clarao (`KaiKai.AtrasoDaSaidaMs`, `KaiKai.AtrasoDoClaraoDaChegadaMs`) existem pra quem esta perto
///      VER o efeito -- ele e desenhado no corpo, e o corpo tem de estar na tela de quem olha.
///   4. Mundo gerado que o servidor ainda nao tem (ninguem esta nele agora): o salto ESPERA a geracao, como o pouso
///      (`PousarEmProcedural`), sem cobrar nada antes de ir, e so avisa se ela demorar.
///
/// (2026-12-07, o pedido 312) O DEVIL BRINGER E ESTE MESMO FUNIL. O dono: "esse poder do demonic deveria ser igual ao kai kai q ja
/// funciona perfeitamente no game". Os dois passam pelo <see cref="SaltarPelaTela"/> com um <see cref="SaltoPelaTela"/> cada: a tela
/// (`KaiKai.TelaKaiKai` / `KaiKai.TelaDevilBringer`), os destinos fixos (os doze do Kai Kai; os onze do Devil Bringer, sem o Ceu) e o
/// emote. O preco, o clarao, a espera e o livro de batismo sao os mesmos. O Rasgo Dimensional, o Atalho Sagrado e o juiz abrem a mesma
/// tela (<see cref="MandarATelaDeDestinos"/>) com as regras deles.
/// ======================================================================
/// </summary>
public partial class GameServer
{
	// =====================================================================
	// OS DEFEITOS INJETADOS (bancada --kaikaiteste) -- falsos em jogo, sempre
	// =====================================================================
	/// <summary>DEFEITO INJETADO: a tela nao abre -- sem destino, a lista volta pro chat, como antes de 2026-10-23.</summary>
	internal static bool KaiKaiListaNoChatDeTeste;

	/// <summary>DEFEITO INJETADO: os mundos gerados do livro de batismo ficam fora (so os doze de sempre).</summary>
	internal static bool KaiKaiSoOsDozeDeTeste;

	/// <summary>DEFEITO INJETADO: o planeta destruido continua na lista, e o salto vai pra ele.</summary>
	internal static bool KaiKaiListaODestruidoDeTeste;

	/// <summary>DEFEITO INJETADO: o nome digitado que aponta dois mundos escolhe o primeiro, em vez de recusar.</summary>
	internal static bool KaiKaiNomeRepetidoEscolheDeTeste;

	/// <summary>DEFEITO INJETADO: sem o clarao do Instant Transmission nas duas pontas (o efeito "kaikai" de antes ia so ao dono, e o
	/// cliente nem o desenhava).</summary>
	internal static bool KaiKaiSemClaraoDeTeste;

	/// <summary>DEFEITO INJETADO: o corpo some no mesmo tique do clarao da saida -- quem fica so ouve o som.</summary>
	internal static bool KaiKaiSomeNaHoraDeTeste;

	/// <summary>DEFEITO INJETADO: o clarao da chegada sai no tique do salto, antes de o corpo entrar no retrato de quem ja esta la.</summary>
	internal static bool KaiKaiClaraoNaHoraDeTeste;

	/// <summary>DEFEITO INJETADO: o mundo gerado que ainda nao nasceu nao e esperado -- o salto vai na hora pro mundo frio, no ponto
	/// de chegada dos mapas feitos a mao (que num mundo gerado pode ser pedra ou agua).</summary>
	internal static bool KaiKaiNaoEsperaOMundoDeTeste;

	/// <summary>DEFEITO INJETADO: o Ki e cobrado no clique, antes de o mundo gerado nascer.</summary>
	internal static bool KaiKaiCobraNaEsperaDeTeste;

	/// <summary>DEFEITO INJETADO: a espera de um mundo que nao nasce nao avisa nem desiste.</summary>
	internal static bool KaiKaiEsperaMudaDeTeste;

	/// <summary>A BANCADA ESCUTA A LISTA QUE VAI PRA TELA, com o verbo da tela (corpo forjado nao tem Peer). Nula em jogo.</summary>
	internal static List<(int Quem, string Verbo, List<DestinoDoKaiKai> Lista)>? EscutaDoKaiKai;

	/// <summary>
	/// (2026-10-27, o pedido 135) O PRECO DO KAI KAI, em Ki: o <see cref="KaiKai.Custo"/> do Ki maximo de um Kai RECEM-NASCIDO, pelo funil
	/// de nascimento de producao -- uma vez so (a ficha de raca nao muda com o servidor no ar). O dono: *"tira o consumo absurdo do kaikai,
	/// faça ele no maximo usar 10% do ki inicial de um kaio, ou seja, bem pouco"*. Era o Ki CHEIO, e o salto zerava o tanque.
	/// </summary>
	private double CustoDoKaiKai => _custoDoKaiKai ??= KaiKai.Custo(KiDeUmKaiRecemNascido());

	private double? _custoDoKaiKai;

	/// <summary>O Ki maximo com que um Kai nasce (a semente fixa: o mesmo numero em todo boot).</summary>
	internal double KiDeUmKaiRecemNascido()
	{
		Jandirus.Core.Stats.Fighter kai = Jandirus.Core.Races.Birth.Nascer(_racas, "Kai", "", new Random(0));
		kai.Statify();
		return kai.MaxKi;
	}

	// =====================================================================
	// O ESTADO
	// =====================================================================
	/// <summary>Uma linha da lista no servidor: o que viaja no fio, a ZONA (o mundo gerado precisa do nome de dentro, que nao
	/// viaja) e se o planeta morreu (o morto sai da tela, e o pedido digitado por ele ouve por que).</summary>
	private readonly record struct DestinoDoKaiKaiNoServidor(DestinoDoKaiKai Fio, ZoneKey Zona, bool Morto);

	/// <summary>Em que ponto um Kai Kai pedido esta: esperando o mundo gerado nascer, piscando antes de sumir, ou ja chegou e falta o
	/// clarao da chegada.</summary>
	private enum FaseDoKaiKai : byte { EsperandoOMundo, Saindo, Chegando }

	private sealed class KaiKaiEmCurso
	{
		public required ServerPlayer Quem;
		public required ZoneKey Zona;
		public required string Chave;
		public required string Nome;
		/// <summary>(2026-12-07, o pedido 312) Por qual tela o salto veio: as frases, a porta e a lista da espera sao as dela.</summary>
		public required SaltoPelaTela Salto;
		public FaseDoKaiKai Fase;
		/// <summary>O corpo celeste do mundo gerado que se espera (o `MundoDaZona` encomenda a geracao com ele).</summary>
		public PlanetaNoEspaco Corpo;
		/// <summary>Onde se chega.</summary>
		public Vec2 Ponto;
		public List<ServerPlayer> Caronas = [];
		/// <summary>Quando entrou na fase de agora (ms).</summary>
		public long Desde;
		/// <summary>A espera ja disse que esta demorando.</summary>
		public bool Avisado;
	}

	/// <summary>Um Kai Kai por corpo, do pedido ao clarao da chegada. Quem sai do jogo leva o seu junto (ver <see cref="TickDoKaiKai"/>).</summary>
	private readonly Dictionary<int, KaiKaiEmCurso> _kaiKaiEmCurso = [];

	private const string EmoteDoKaiKai = "parece estar se concentrando... grita 'Kai Kai!' e some!";

	/// <summary>(2026-12-07, o pedido 312) O emote do Devil Bringer (`demon.dm:180` e o rasgo), o mesmo de antes do pedido.</summary>
	private const string EmoteDoDevilBringer = "parece estar se concentrando... rasga um buraco na realidade e some!";

	/// <summary>
	/// (2026-12-07, o pedido 312) O QUE MUDA ENTRE O KAI KAI E O DEVIL BRINGER: a tela, os destinos fixos e o emote -- e mais nada. As
	/// duas instancias sao propriedades de corpo (e nao campos estaticos): a lista fixa mora noutro arquivo do `GameServer`, e a ordem
	/// dos inicializadores estaticos entre arquivos parciais nao e definida.
	/// </summary>
	private sealed record SaltoPelaTela(TelaDeDestinos Tela, string[] Fixos, string Emote);

	private static SaltoPelaTela SaltoDoKaiKai => new(KaiKai.TelaKaiKai, DestinosDoKaiKaiG11, EmoteDoKaiKai);

	private static SaltoPelaTela SaltoDoDevilBringer => new(KaiKai.TelaDevilBringer, DestinosDoDevilBringerG11, EmoteDoDevilBringer);

	// =====================================================================
	// O VERBO
	// =====================================================================
	private void KaiKaiG11(ServerPlayer pl, string arg)
	{
		if (RecusarPelaMenteFragmentada(pl)) return;
		SaltarPelaTela(pl, arg, SaltoDoKaiKai);
	}

	/// <summary>
	/// O SALTO PELA TELA -- o corpo do Kai Kai, e desde 2026-12-07 (o pedido 312) tambem o do Devil Bringer: sem destino manda a lista
	/// pra tela; com destino, confere e salta. O que muda entre os dois vem em <paramref name="s"/>.
	/// </summary>
	private void SaltarPelaTela(ServerPlayer pl, string arg, SaltoPelaTela s)
	{
		// A PORTA ANTES DA LISTA (`kai.dm:114-115`). No clique ela e perguntada de novo: entre a tela aberta e o botao da pra ter
		// gastado Ki, levado um agarrao ou caido. (2026-10-27, o pedido 135) O pedagio e o preco do salto, e nao mais o Ki cheio.
		if (!PortaDoSaltoDePlaneta(pl, kiCheio: true, fixo: (CustoDoKaiKai, s.Tela.ONome))) return;

		List<DestinoDoKaiKaiNoServidor> todos = TodosOsDestinosDoKaiKai(pl, s.Fixos);
		if (arg.Length == 0)
		{
			MandarATelaDoKaiKai(pl, s.Tela, [.. todos.Where(DaTela).Select(d => d.Fio)]);
			return;
		}

		if (DestinoPedidoAoKaiKai(pl, arg, todos, s.Tela) is not { } d) return;
		if (d.Morto && !KaiKaiListaODestruidoDeTeste)
		{
			Avisar(pl, string.Format("{0} não existe mais: {1} não chega lá.", d.Fio.Nome, s.Tela.ONome));
			return;
		}
		if (d.Fio.Aqui)
		{
			Avisar(pl, $"você já está em {d.Fio.Nome}.");
			return;
		}

		// O PEDIDO NOVO TROCA O ANTIGO: quem esperava um mundo nascer e escolheu outro destino nao salta duas vezes.
		_kaiKaiEmCurso.Remove(pl.Id);

		// OS DOZE DE SEMPRE pousam no berco do planeta, chao firme (2026-10-24, dono: "Usar o berco do planeta" -- o `SpawnPos` fixo de
		// antes caia na agua de Namek). O mesmo ponto do Devil Bringer e do Rasgo: ver `ChegadaDoSaltoDePlaneta`.
		if (!d.Fio.Gerado)
		{
			ComecarOSaltoDoKaiKai(pl, d.Zona, d.Fio.Chave, d.Fio.Nome, ChegadaDoSaltoDePlaneta(d.Zona), s);
			return;
		}

		// O MUNDO GERADO: o corpo dele no ceu (a geracao precisa dele -- e e pra la que a decolagem devolve) e a chegada que o
		// proprio gerador garantiu livre (`TerrenoGerado.Spawn`), e nao o ponto dos mapas feitos a mao.
		if (CorpoGerado.DaZona(SeedDoUniverso, d.Zona) is not { } achado)
		{
			Avisar(pl, "esse mundo não fica neste universo.");
			return;
		}
		if (KaiKaiNaoEsperaOMundoDeTeste)
		{
			ComecarOSaltoDoKaiKai(pl, d.Zona, d.Fio.Chave, d.Fio.Nome, SpawnPos, s);
			return;
		}
		if (MundoDaZona(d.Zona, achado.Corpo) is { } viva)
		{
			ComecarOSaltoDoKaiKai(pl, d.Zona, d.Fio.Chave, d.Fio.Nome, viva.Chegada, s);
			return;
		}

		// O MUNDO ESTA NASCENDO numa thread propria (o `MundoDaZona` acabou de encomenda-lo): o salto espera, e NADA se paga antes de
		// ir -- o Ki, a recarga e a carona saem no salto de verdade, pela mesma porta (`EsperarOMundoDoKaiKai`).
		if (KaiKaiCobraNaEsperaDeTeste) pl.Ficha.Ki = 0;
		_kaiKaiEmCurso[pl.Id] = new KaiKaiEmCurso
		{
			Quem = pl, Zona = d.Zona, Chave = d.Fio.Chave, Nome = d.Fio.Nome, Salto = s,
			Fase = FaseDoKaiKai.EsperandoOMundo, Corpo = achado.Corpo, Desde = NowMs(),
		};
		GD.Print($"[kaikai] {pl.Name} espera {d.Zona} nascer pra saltar");
	}

	// =====================================================================
	// A LISTA
	// =====================================================================
	/// <summary>
	/// TODOS OS DESTINOS, os mortos inclusive (marcados): os fixos que tem mapa neste servidor, na ordem do DM (os doze do Kai Kai; os
	/// onze do Devil Bringer -- 2026-12-07, o pedido 312), e os mundos gerados do livro de batismo -- o que algum jogador pisou --, por
	/// nome. O nome e o que o jogador le: o batismo, se houver; senao o de sempre (<see cref="KaiKai.NomePadrao"/>) ou o do mundo gerado.
	/// </summary>
	private List<DestinoDoKaiKaiNoServidor> TodosOsDestinosDoKaiKai(ServerPlayer pl, string[] fixos)
	{
		var lista = new List<DestinoDoKaiKaiNoServidor>();
		foreach (string d in fixos)
		{
			if (_catalogo?.Get(d) == null) continue;   // sem mapa neste servidor nao ha onde chegar
			ZoneKey z = ZoneKey.Premade(d);
			lista.Add(new DestinoDoKaiKaiNoServidor(
				new DestinoDoKaiKai(d, _batismos.NomeVisto(d, KaiKai.NomePadrao(d)), Gerado: false, Aqui: pl.Zone.Equals(z)),
				z, ZonaMorta(z)));
		}
		if (KaiKaiSoOsDozeDeTeste) return lista;

		var gerados = new List<DestinoDoKaiKaiNoServidor>();
		foreach (NomeDePlaneta n in _batismos.Todos)
		{
			// SO O MUNDO GERADO: o pre-feito batizado ja e um dos doze (e o batismo dele ja entrou no nome la em cima).
			if (n.Original.Length == 0 || !ChaveDePlaneta.Ler(n.Chave, n.Original, out ChaveDePlaneta c) || c.PreFeito) continue;
			if (n.Original is Sistemas.NomeDeVampa or Yardrat.Nome) continue;
			ZoneKey z = ZoneKey.Procedural(n.Original, c.Seed);
			string nome = n.Nome.Length > 0 ? n.Nome : n.Original;
			gerados.Add(new DestinoDoKaiKaiNoServidor(new DestinoDoKaiKai(n.Chave, nome, Gerado: true, Aqui: pl.Zone.Equals(z)), z, ZonaMorta(z)));
		}
		gerados.Sort((a, b) =>
		{
			int porNome = string.Compare(a.Fio.Nome, b.Fio.Nome, StringComparison.OrdinalIgnoreCase);
			return porNome != 0 ? porNome : string.CompareOrdinal(a.Fio.Chave, b.Fio.Chave);
		});
		lista.AddRange(gerados);
		return lista;
	}

	/// <summary>O que aparece na tela: o planeta destruido nao (decisao do dono).</summary>
	private static bool DaTela(DestinoDoKaiKaiNoServidor d) => !d.Morto || KaiKaiListaODestruidoDeTeste;

	/// <summary>
	/// A lista vai pra TELA de quem pediu, e uma linha no chat diz onde ela esta. (2026-12-07, o pedido 312) A tela e a do verbo que
	/// pediu (<paramref name="tela"/>): o fio leva o verbo, e o clique volta como `verbo:chave`.
	/// </summary>
	private void MandarATelaDoKaiKai(ServerPlayer pl, TelaDeDestinos tela, List<DestinoDoKaiKai> fio)
	{
		if (KaiKaiListaNoChatDeTeste)
		{
			Avisar(pl, $"{tela.ONome} alcanca: {string.Join(", ", fio.Select(d => d.Chave))}");
			Avisar(pl, $"para ir: {tela.Verbo}:<destino>");
			return;
		}
		EscutaDoKaiKai?.Add((pl.Id, tela.Verbo, fio));
		if (pl.Peer != null)
		{
			NetDataWriter w = Protocol.Begin(Protocol.S2C.DestinosDoKaiKai);
			FioDoKaiKai.Escrever(w, tela.Verbo, fio);
			pl.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
		// A LINHA DO CHAT e tambem o que o verbo "responde" a quem nao tem tela (a bancada do catalogo aperta o verbo nu num corpo
		// sem cliente e exige uma resposta).
		Avisar(pl, string.Format("para onde? Escolha o destino na tela {0}.", tela.NaTela));
	}

	/// <summary>
	/// (2026-12-07, o pedido 312) A TELA DOS SALTOS DE LISTA FIXA (o Rasgo Dimensional, o Atalho Sagrado, o juiz): os destinos que tem
	/// mapa neste servidor, com o nome que o jogador le e o "voce esta aqui"; sem mundo gerado. A porta e o preco de cada um continuam
	/// no verbo dele, antes de chegar aqui; o clique volta pelo mesmo verbo, que confere tudo de novo.
	/// </summary>
	private void MandarATelaDeDestinos(ServerPlayer pl, TelaDeDestinos tela, IEnumerable<string> zonas)
	{
		List<DestinoDoKaiKai> fio = [];
		foreach (string z in zonas)
			if (_catalogo?.Get(z) != null)
				fio.Add(new DestinoDoKaiKai(z, _batismos.NomeVisto(z, KaiKai.NomePadrao(z)), Gerado: false, Aqui: pl.Zone.Equals(ZoneKey.Premade(z))));
		MandarATelaDoKaiKai(pl, tela, fio);
	}

	/// <summary>
	/// O DESTINO PEDIDO: a CHAVE exata primeiro (e o que o botao manda), depois o NOME -- o que se le na tela ou o nome do mapa,
	/// sem caixa e sem sublinhado. Nome que aponta mais de um mundo recusa: mundo gerado repete nome, e o batismo de um pode ser o
	/// nome de outro. Nulo = ja falou por que.
	/// </summary>
	private DestinoDoKaiKaiNoServidor? DestinoPedidoAoKaiKai(ServerPlayer pl, string arg, List<DestinoDoKaiKaiNoServidor> todos, TelaDeDestinos tela)
	{
		foreach (DestinoDoKaiKaiNoServidor d in todos)
			if (string.Equals(d.Fio.Chave, arg, StringComparison.OrdinalIgnoreCase)) return d;

		List<DestinoDoKaiKaiNoServidor> iguais =
			[.. todos.Where(d => KaiKai.MesmoNome(d.Fio.Nome, arg) || KaiKai.MesmoNome(d.Zona.Name, arg))];
		if (iguais.Count == 0)
		{
			Avisar(pl, string.Format("{0} não alcança '{1}'.", tela.ONome, arg));
			return null;
		}
		if (iguais.Count > 1 && !KaiKaiNomeRepetidoEscolheDeTeste)
		{
			Avisar(pl, string.Format("há mais de um mundo chamado '{0}': escolha na tela {1}.", arg, tela.NaTela));
			return null;
		}
		return iguais[0];
	}

	// =====================================================================
	// O SALTO
	// =====================================================================
	/// <summary>
	/// O SALTO DECIDIDO: paga (o preco do salto -- <see cref="CustoDoKaiKai"/>, o pedido 135 --, a recarga, o emote e a carona --
	/// `PagarOSaltoDePlaneta`, o mesmo do RiftTeleport e do Atalho Sagrado), pisca na saida e espera <see cref="KaiKai.AtrasoDaSaidaMs"/>
	/// pra sumir: o clarao e desenhado no corpo, e quem fica so o ve se o corpo ainda estiver na zona dele. (2026-12-07, o pedido 312) O
	/// emote e o de <paramref name="s"/>; o preco e o mesmo pros dois.
	/// </summary>
	private void ComecarOSaltoDoKaiKai(ServerPlayer pl, ZoneKey zona, string chave, string nome, Vec2 ponto, SaltoPelaTela s)
	{
		List<ServerPlayer> caronas = PagarOSaltoDePlaneta(pl, kiCheio: true, comCarona: true, s.Emote, custoFixo: CustoDoKaiKai);
		ClaraoDoKaiKai(pl, caronas);
		var e = new KaiKaiEmCurso
		{
			Quem = pl, Zona = zona, Chave = chave, Nome = nome, Salto = s,
			Fase = FaseDoKaiKai.Saindo, Ponto = ponto, Caronas = caronas, Desde = NowMs(),
		};
		_kaiKaiEmCurso[pl.Id] = e;
		if (KaiKaiSomeNaHoraDeTeste) SumirPeloKaiKai(e);
	}

	/// <summary>
	/// O CORPO SOME E CHEGA, com as caronas que o pagamento colheu. Quem ficou preso nos 0,2 s (a Sala do Tempo, um selo, o bolso de
	/// uma fusao) nao sai -- e a carona que ficou presa fica. O clarao da chegada espera o corpo entrar no retrato da zona de quem ja
	/// esta la (<see cref="KaiKai.AtrasoDoClaraoDaChegadaMs"/>).
	/// </summary>
	private void SumirPeloKaiKai(KaiKaiEmCurso e)
	{
		ServerPlayer pl = e.Quem;
		if (PorQueNaoSaiDaqui(pl) is { Length: > 0 } preso)
		{
			_kaiKaiEmCurso.Remove(pl.Id);
			Avisar(pl, preso);
			return;
		}
		List<ServerPlayer> caronas = [.. e.Caronas.Where(c => _players.ContainsKey(c.Id) && !c.Ficha.dead && PorQueNaoSaiDaqui(c).Length == 0)];
		Saltar(pl, e.Zona, e.Ponto, caronas, "te leva junto no teleporte.");
		// (2026-12-07, o pedido 312) sem o "sem uma gota de energia": desde o pedido 135 o salto cobra so o preco, e a frase mentia
		Avisar(pl, caronas.Count == 0
			? $"voce reaparece em {e.Nome}."
			: $"voce reaparece em {e.Nome}, com {caronas.Count} pessoa{(caronas.Count == 1 ? "" : "s")} a tiracolo.");
		GD.Print($"[kaikai] {pl.Name} saltou ate {e.Nome} ({e.Zona}) com {caronas.Count} de carona");

		e.Caronas = caronas;
		e.Fase = FaseDoKaiKai.Chegando;
		e.Desde = NowMs();
		if (KaiKaiClaraoNaHoraDeTeste)
		{
			_kaiKaiEmCurso.Remove(pl.Id);
			ClaraoDoKaiKai(pl, caronas);
		}
	}

	/// <summary>
	/// O CLARAO DO INSTANT TRANSMISSION em quem salta e em cada carona, onde cada um esta agora: o mesmo pacote e o mesmo desenho
	/// (`PiscarNaZona` -> `S2C.TransmissaoPiscar` -> `World.PiscarDaTransmissao`: o efeito de desviar um golpe e o
	/// `instanttransmission.wav` posicionado), mandado a zona inteira -- quem esta longe ve e nao ouve.
	/// </summary>
	private void ClaraoDoKaiKai(ServerPlayer pl, List<ServerPlayer> caronas)
	{
		if (KaiKaiSemClaraoDeTeste) return;
		PiscarNaZona(pl.Zone, pl.Id, pl.Pos);
		foreach (ServerPlayer c in caronas)
			if (_players.ContainsKey(c.Id)) PiscarNaZona(c.Zone, c.Id, c.Pos);
	}

	// =====================================================================
	// O TIQUE -- chamado logo depois da colheita dos mundos gerados (`GameServer.cs`)
	// =====================================================================
	/// <summary>
	/// OS KAI KAI EM CURSO: o mundo que nasceu leva quem o esperava, o corpo que piscou some, e quem chegou pisca. Quem saiu do jogo
	/// (ou o corpo forjado que uma bancada tirou) leva o pedido junto -- pela referencia do corpo, e nao so pelo id.
	/// </summary>
	private void TickDoKaiKai()
	{
		if (_kaiKaiEmCurso.Count == 0) return;
		long agora = NowMs();
		foreach (KaiKaiEmCurso e in _kaiKaiEmCurso.Values.ToList())
		{
			if (!_players.TryGetValue(e.Quem.Id, out ServerPlayer? pl) || !ReferenceEquals(pl, e.Quem))
			{
				_kaiKaiEmCurso.Remove(e.Quem.Id);
				continue;
			}
			switch (e.Fase)
			{
				case FaseDoKaiKai.EsperandoOMundo:
					EsperarOMundoDoKaiKai(e, agora);
					break;
				case FaseDoKaiKai.Saindo:
					if (agora - e.Desde >= KaiKai.AtrasoDaSaidaMs) SumirPeloKaiKai(e);
					break;
				case FaseDoKaiKai.Chegando:
					if (agora - e.Desde >= KaiKai.AtrasoDoClaraoDaChegadaMs)
					{
						_kaiKaiEmCurso.Remove(pl.Id);
						ClaraoDoKaiKai(pl, e.Caronas);
					}
					break;
			}
		}
	}

	/// <summary>
	/// A ESPERA DE UM MUNDO GERADO. Nasceu: a porta e a lista de novo (o tempo passou -- o Ki gasto, um agarrao, o planeta que morreu)
	/// e o salto, com o preco cobrado SO agora. Nao nasceu: depois de <see cref="KaiKai.EsperaSemAvisoMs"/> avisa uma vez, e depois de
	/// <see cref="KaiKai.TetoDaEsperaMs"/> desiste (uma geracao que caiu na thread nao prende o pedido pra sempre).
	/// </summary>
	private void EsperarOMundoDoKaiKai(KaiKaiEmCurso e, long agora)
	{
		ServerPlayer pl = e.Quem;
		if (MundoDaZona(e.Zona, e.Corpo) is { } viva)
		{
			_kaiKaiEmCurso.Remove(pl.Id);
			if (!PortaDoSaltoDePlaneta(pl, kiCheio: true, fixo: (CustoDoKaiKai, e.Salto.Tela.ONome))) return;
			if (!TodosOsDestinosDoKaiKai(pl, e.Salto.Fixos).Exists(d => d.Fio.Chave == e.Chave && DaTela(d)))
			{
				Avisar(pl, string.Format("{0} não existe mais: {1} não chega lá.", e.Nome, e.Salto.Tela.ONome));
				return;
			}
			ComecarOSaltoDoKaiKai(pl, e.Zona, e.Chave, e.Nome, viva.Chegada, e.Salto);
			return;
		}
		if (KaiKaiEsperaMudaDeTeste) return;

		long esperou = agora - e.Desde;
		if (esperou >= KaiKai.TetoDaEsperaMs)
		{
			_kaiKaiEmCurso.Remove(pl.Id);
			Avisar(pl, string.Format("{0} não terminou de se formar: {1} foi desfeito, e o seu Ki ficou com você.", e.Nome, e.Salto.Tela.ONome));
			return;
		}
		if (!e.Avisado && esperou >= KaiKai.EsperaSemAvisoMs)
		{
			e.Avisado = true;
			Avisar(pl, string.Format("{0} ainda está se formando: {1} sai assim que ele existir.", e.Nome, e.Salto.Tela.ONome));
		}
	}

	// =====================================================================
	// AS PORTAS DE BANCADA -- o relogio, e so ele (quem decide continua sendo o tique de producao)
	// =====================================================================
	/// <summary>Em que fase esta o Kai Kai deste corpo (nulo = nenhum).</summary>
	internal string? FaseDoKaiKaiDeTeste(int id) => _kaiKaiEmCurso.TryGetValue(id, out KaiKaiEmCurso? e) ? e.Fase.ToString() : null;

	/// <summary>Pra onde vai o Kai Kai deste corpo: a chave do destino (nulo = nenhum).</summary>
	internal string? ChaveDoKaiKaiDeTeste(int id) => _kaiKaiEmCurso.TryGetValue(id, out KaiKaiEmCurso? e) ? e.Chave : null;

	/// <summary>
	/// O relogio do salto em curso deste corpo vence agora, e o tique de producao anda uma vez: na saida o corpo some, na chegada ele
	/// pisca. Falso se nao havia salto andando -- a espera de um mundo gerado nao se vence aqui, ela depende da geracao.
	/// </summary>
	internal bool VencerOKaiKaiDeTeste(int id)
	{
		if (!_kaiKaiEmCurso.TryGetValue(id, out KaiKaiEmCurso? e) || e.Fase == FaseDoKaiKai.EsperandoOMundo) return false;
		e.Desde = NowMs() - Math.Max(KaiKai.AtrasoDaSaidaMs, KaiKai.AtrasoDoClaraoDaChegadaMs) - 1;
		TickDoKaiKai();
		return true;
	}

	/// <summary>O salto inteiro de uma vez: some, chega e pisca.</summary>
	internal void TerminarOKaiKaiDeTeste(int id)
	{
		for (int i = 0; i < 4 && VencerOKaiKaiDeTeste(id); i++) { }
	}

	/// <summary>A espera de um mundo gerado ficou "antiga" em tantos ms (o aviso e a desistencia sao medidos assim).</summary>
	internal void EnvelhecerAEsperaDoKaiKaiDeTeste(int id, long ms)
	{
		if (_kaiKaiEmCurso.TryGetValue(id, out KaiKaiEmCurso? e)) e.Desde -= ms;
	}

	/// <summary>Esquece o Kai Kai deste corpo, em qualquer fase.</summary>
	internal void EsquecerOKaiKaiDeTeste(int id) => _kaiKaiEmCurso.Remove(id);
}
