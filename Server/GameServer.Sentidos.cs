using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-20, o pedido 476) A aba Sense pertence a skill, com ou sem scouter. Equipar o aparelho permite
/// ligar o visor com G. As duas leituras sao pessoais e independentes, inclusive no fio. O snapshot da
/// zona, compartilhado ate com quem nao tem nenhuma das duas, continua sem BP.
///
/// ============================ (2026-10-18) OS CINCO NIVEIS DO SENSE -- e o que veio do DM, logo abaixo ============================
/// *"adicione niveis na skill de sense, assim aumentando a area de efeito, começando no campo de visao, dps regiao, dps planeta, dps
/// sistema, e dps o universo (no caso do universo o player so vai sentir chefes e jogadores...)"*. O alcance passou a ser o NIVEL DA SKILL
/// (`SenseEmNiveis`): campo de visao (15 tiles), regiao (60 tiles) -- os dois com NPC --, planeta (a zona inteira), sistema (os outros
/// planetas da mesma estrela e o espaco dela) e universo -- os tres so jogador e chefe. O contador `kiawarenessskill` da arvore da Mente
/// ficou como PISO (`NivelDoSense`). O bloco de baixo e o desenho do DM, que este substitui: os tres alcances pelo contador, o NPC so no
/// perto, e o piso dos 5 milhoes da galaxia -- que saiu.
/// =================================================================================================================================
///
/// ============================ O QUE CADA ALCANCE VIA NO DM (Sense2.0.dm:20-35) ============================
/// A skill Sense tem UM nivel so (`maxlevel = 1`, `Sense2.0.dm:8`); os tres alcances acendem pelo
/// CONTADOR `kiawarenessskill` da arvore da Mente, e nao pelo nivel dela:
///   * `gotsense`  -- `kiawarenessskill >= 1`  (`:22`): PERTO -- a mesma zona, ate 15 tiles (`HtmlUI.dm:371`);
///                    o nome (so de quem se conhece), o poder RELATIVO ao meu e a vida em %;
///   * `gotsense2` -- `kiawarenessskill >= 20` (`:27`): NESTE MUNDO -- a zona inteira, com distancia e rumo;
///   * `gotsense3` -- `kiawarenessskill >= 60` (`:32`): NA GALAXIA -- qualquer zona, so quem tem BP acima de
///                    5.000.000 (`HtmlUI.dm:389`), com o lugar e sem coordenada ("(?,?,z)").
/// O primeiro alcance vale sempre que o bit `Poder.Sense` esta aceso (a skill esta no livro -- e a porta
/// que o port ja usava pra aba existir, `GameServer.Skills.cs`, `AplicarPoderes`); os outros dois pelo
/// contador, que a arvore da Mente escreve (`--menteskills`, `--arvoreteste`).
///
/// QUEM NAO SE SENTE, literal do DM (`HtmlUI.dm:369-370`, os mesmos tres da telepatia -- ver
/// <see cref="AchoAEnergiaG4"/>): quem esta escondido (`isconcealed`), quem e Android, e quem expressa 5
/// de BP ou menos. Na galaxia o DM testa so Android e o piso de 5 milhoes (`:387-388`) -- reproduzido
/// igual, e anotado: um invisivel com 5 milhoes de BP e sentido de outro planeta, como no original.
///
/// OS DOIS PISOS SAO MEDIDOS SEM A BARRA DE PODER -- DIVERGENCIA DECLARADA das linhas acima, regra do dono de
/// 2026-10-12: *"vc mudar teu poder na barra de % n esconde o ki do scouter, ou sense, so serve pra se segurar ou
/// usar todo o poder, esconder o ki totalmente so com relaxar"*. Quem se segura continua em toda lista em que
/// estaria com o poder inteiro (com a leitura baixa que a barra lhe da); quem RELAXA expressa a constante 5 e sai
/// de todas. Ver <see cref="TemEnergiaQueSeSente"/> e `PoderEmUso.SemABarra`.
/// Cadaver nao entra em alcance nenhum: no DM ele e um `/obj` (`Corpse.dm:1`), nao um mob, e nunca
/// esteve em lista nenhuma.
///
/// NESTE MUNDO e NA GALAXIA varrem `player_list` no DM -- so JOGADOR. Aqui a lista e uma so (`_players`),
/// entao a peneira e <see cref="Gente.EhNpcDoMundo"/>: cidadao, Rei e chefe de saga ficam de fora desses
/// dois alcances; PERTO (que no DM e `current_area.contents`, todo mob) ve tambem os NPCs.
///
/// (2026-12-20, o pedido 476) O visor le o mapa atual inteiro, inclusive os NPCs comuns que antes ficavam
/// fora do Scan alem de 40 tiles. A fauna viva inclui bichos com menos de seis de BP por natureza. Continua
/// valendo o sigilo de quem esconde a energia, dos androides, do ki divino e dos valores acima do teto.
/// O Sense segue os cinco alcances de sempre, com nomes de NPC e razao de poder, nunca BP em numero.
///
/// ============================ A SALA DO TEMPO E OUTRA DIMENSAO (dono, 2026-10-31, o pedido 199) ============================
/// *"n permita sentir o ki de pessoas dentro da sala do tempo usando sense mesmo ele em nivel 5, nem de dentro e nem pra fora da sala do
/// tempo, por serem outras dimensao o sense n sente ninguem fora nem dentro"*. Qualquer Sala (a da Terra e as de planeta,
/// `SalaDoTempo.EhUmaSala`) e uma zona propria, entao so os alcances de OUTRA zona (o sistema e o universo) a atravessavam: de fora, quem
/// esta la dentro nao se sente; de dentro, ninguem de fora. Quem divide a MESMA sala se sente como sempre (a mesma zona -- a mesma
/// dimensao). O Scan ja nao cruzava zona nenhuma. So a aba Sense, literal: o convite da Genkidama, que usa o mesmo alcance
/// (`AlcanceDoSense`), nao mudou.
///
/// ============================ QUEM ESTA ABSORVIDO TAMBEM (dono, 2026-11-02, o pedido 224) ============================
/// *"assim como sala do tempo n permita dar sense em quem esta absorvido e nem quem ta absorvido conseguir dar sense pra fora"*. Quem um
/// Majin absorveu esta no INTERIOR dele (`InteriorDoMajin.De`, uma zona por Majin -- a gosma do pedido 219 leva pro mesmo lugar), entao
/// e a mesma porta da Sala: de fora ninguem sente o absorvido (nem o Majin que o tem dentro), e de dentro o absorvido nao sente ninguem
/// de fora (nem o Majin). Quem esta preso no MESMO Majin se sente como sempre (a mesma zona), e o guardiao la de dentro tambem. Outro
/// `Interior` (a Capital Ship, a mente, o selo) nao e absorcao e nao muda.
///
/// ============================ QUANDO SAI ============================
/// A aba Sense sai a 1 Hz, o visor ativo a 3 Hz. Os dois so reenviam quando muda o que o cliente recebe.
/// ==================================================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>Quem expressa isto de BP ou menos nao tem energia pra sentir -- `D.expressedBP <= 5` (`HtmlUI.dm:370`).</summary>
	public const double BpMinimoSentivel = 5;

	/// <summary>
	/// (2026-10-18) O PISO PELA ARVORE DA MENTE: o `kiawarenessskill` que no DM acendia o segundo alcance (`Sense2.0.dm:27`) da no minimo o
	/// nivel do PLANETA -- ver `SenseEmNiveis`.
	/// </summary>
	public const double PericiaDoPlaneta = 20;

	/// <summary>...e o que acendia o terceiro (`Sense2.0.dm:32`) da no minimo o do SISTEMA.</summary>
	public const double PericiaDaGalaxia = 60;

	/// <summary>Os cinco alcances, como o pacote os nomeia (`PresencaState.Alcance`) -- os niveis do `SenseEmNiveis`.</summary>
	public const byte AlcanceVisao = Jandirus.Core.Skills.SenseEmNiveis.CampoDeVisao, AlcanceRegiao = Jandirus.Core.Skills.SenseEmNiveis.Regiao,
						  AlcancePlaneta = Jandirus.Core.Skills.SenseEmNiveis.Planeta, AlcanceSistema = Jandirus.Core.Skills.SenseEmNiveis.Sistema,
						  AlcanceUniverso = Jandirus.Core.Skills.SenseEmNiveis.Universo;

	/// <summary>DEFEITO INJETADO (`--sentidosteste`): o nivel da skill nao abre alcance nenhum -- so o contador, o jogo de antes. Falso em jogo, sempre.</summary>
	internal static bool SenseSemNiveisDeTeste;

	/// <summary>DEFEITO INJETADO (`--sentidosteste`, `--diagsentidos`): o Sense de outra zona atravessa a Sala do Tempo -- o jogo de antes do pedido 199. Lido pelo `SentidosDe`. Falso em jogo, sempre.</summary>
	internal static bool SenseCruzaASalaDeTeste;

	/// <summary>DEFEITO INJETADO (`--sentidosteste`, `--diagsentidos`): o Sense de outra zona atravessa o corpo do Majin -- o jogo de antes do pedido 224. Lido pelo `SentidosDe`. Falso em jogo, sempre.</summary>
	internal static bool SenseCruzaOInteriorDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v021teste`): o NPC comum volta a ficar fora do scan e a ir sem nome no Sense --
	/// a v0.2.0. Usado pelo visor e pela identidade do Sense. Falso em jogo, sempre.
	/// </summary>
	internal static bool NpcSemNomeNemLeituraDeTeste;

	/// <summary>
	/// A BANCADA ESCUTA O QUE SAIU, pelo mesmo motivo do `EscutaDeAtributos`: pacote que saiu no fio nao
	/// volta, e corpo forjado nao tem `Peer`. Nula em jogo; com ela ligada o tique tambem considera corpos
	/// sem tela -- e o unico jeito de a bancada exercitar o proprio <see cref="TickDosSentidos"/>.
	/// </summary>
	internal static List<(int Quem, NetDataWriter Pacote)>? EscutaDeSentidos;

	/// <summary>
	/// A ULTIMA LISTA QUE CADA UM RECEBEU, resumida numa assinatura. Por id, e nao num campo do
	/// `ServerPlayer` (a classe dele mora em `GameServer.cs`); a poda no comeco de cada tique tira quem
	/// saiu do mundo, e quem perde o sentido perde a assinatura junto -- pra lista sair de novo quando ele
	/// voltar, mesmo que seja igual a de antes.
	/// </summary>
	private readonly Dictionary<int, string> _sigSentidos = [];

	/// <summary>Tem a skill Sense (o bit que `AplicarPoderes` acende quando ela esta no livro).</summary>
	internal static bool TemSense(ServerPlayer pl) => (pl.Poderes & Protocol.Poder.Sense) != 0;

	/// <summary>
	/// O TIQUE DE 1 Hz: quem sente, recebe a lista -- se ela mudou. Pendurado no laco de um segundo do
	/// `Tick` (`GameServer.cs`), ao lado do convivio, e pela mesma razao: nada aqui e evento de quadro.
	/// </summary>
	private void TickDosSentidos()
	{
		if (_sigSentidos.Count > 0)
			foreach (int id in _sigSentidos.Keys.ToList())
				if (!_players.ContainsKey(id)) _sigSentidos.Remove(id);

		foreach (ServerPlayer pl in _players.Values)
		{
			// CORPO SEM TELA NAO LE ABA NENHUMA -- e montar a lista custa uma varredura da zona. A escuta
			// da bancada e a unica excecao, porque corpo forjado nunca tem `Peer`.
			if (pl.Peer == null && EscutaDeSentidos == null) continue;
			if (!TemSense(pl)) { _sigSentidos.Remove(pl.Id); continue; }
			MandarSentidos(pl);
		}
	}

	/// <summary>Monta, assina, e so manda se a assinatura mudou -- o idioma do `MandarAtributos`.</summary>
	private void MandarSentidos(ServerPlayer pl)
	{
		List<Protocol.PresencaState> lista = SentidosDe(pl);
		byte nivel = (byte)NivelDoSense(pl);
		byte nivelIt = NivelItNoFio(pl);
		// (2026-10-23) A MAESTRIA DO IT viaja no pacote do nivel, e a assinatura a inclui: subir a maestria remanda o cartao.
		TransmissaoState it = EstadoDaTransmissao(pl, nivelIt);
		string sig = AssinaturaDosSentidos(nivel, nivelIt, lista) + AssinaturaDaTransmissao(it);
		if (_sigSentidos.TryGetValue(pl.Id, out string? antiga) && antiga == sig) return;
		_sigSentidos[pl.Id] = sig;

		NetDataWriter w = PacoteDeSentidos(nivel, lista);
		EscutaDeSentidos?.Add((pl.Id, w));
		pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		EnviarNivelDaTransmissao(pl, it);
	}

	/// <summary>O nivel da skill e as presencas relativas do Sense. A bancada abre com o leitor do cliente.</summary>
	private static NetDataWriter PacoteDeSentidos(byte nivel, List<Protocol.PresencaState> lista)
	{
		NetDataWriter w = Protocol.Begin(Protocol.S2C.Sentidos);
		w.PutSentidos(nivel, lista);
		return w;
	}

	/// <summary>
	/// O nivel do Instant Transmission, no pacote proprio, junto da lista: a aba decide o botao por ele. (2026-10-23) E a maestria
	/// e o que ela rende, depois do nivel -- o corpo do pacote e o <see cref="FioDaTransmissao"/>.
	/// </summary>
	private static void EnviarNivelDaTransmissao(ServerPlayer pl, TransmissaoState it)
	{
		NetDataWriter w = Protocol.Begin(Protocol.S2C.NivelDaTransmissao);
		FioDaTransmissao.Escrever(w, it);
		pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// A razao de poder ja sai arredondada. Uma variacao que nao muda o numero na tela nao provoca reenvio.
	/// </summary>
	private static string AssinaturaDosSentidos(byte nivel, byte nivelIt, List<Protocol.PresencaState> lista)
	{
		var sb = new System.Text.StringBuilder();
		sb.Append(nivel).Append('T').Append(nivelIt);
		foreach (Protocol.PresencaState p in lista)
			sb.Append('|').Append(p.Nome).Append('/').Append(p.Assinatura).Append('/').Append(p.Alcance)
			  .Append('/').Append(p.PoderRelativo).Append('/').Append(p.Bp)
			  .Append('/').Append(p.Distancia).Append('/').Append(p.Rumo).Append('/').Append(p.X)
			  .Append('/').Append(p.Y).Append('/').Append(p.Zona).Append('/').Append(p.Chefe ? 'c' : '-')
			  .Append('#').Append(p.Corpo);
		return sb.ToString();
	}

	/// <summary>
	/// (2026-10-18) O NIVEL DO SENSE DESTE CORPO -- o alcance dele (`SenseEmNiveis`): o nivel da skill, com o PISO da arvore da Mente (o
	/// contador que abria os alcances do DM: 20 = o planeta, 60 = o sistema), e nunca abaixo do campo de visao (a skill comprada nasce no 0).
	/// </summary>
	internal static int NivelDoSense(ServerPlayer pl) =>
		Math.Max(Math.Max(SenseSemNiveisDeTeste ? 0 : pl.Niveis.Nivel(Jandirus.Core.Skills.SenseEmNiveis.Path), AlcanceVisao),
					pl.Ficha.kiawarenessskill >= PericiaDaGalaxia ? AlcanceSistema
					: pl.Ficha.kiawarenessskill >= PericiaDoPlaneta ? AlcancePlaneta
					: AlcanceVisao);

	/// <summary>
	/// (2026-10-18) EM QUE SISTEMA ESTELAR ESTE CORPO ESTA: o do planeta (pre-feito ou gerado) ou o do ponto do espaco. Um sistema cabe inteiro
	/// na sua celula (`Sistemas`), entao a celula e o sistema. Nulo onde nao ha sistema (o Outro Mundo, os interiores, a mente).
	/// </summary>
	private SistemaId? SistemaDe(ServerPlayer o)
	{
		if (Espaco.EhEspaco(o.Zone)) return SistemaId.De(o.Pos);
		if (EhZonaProcedural(o.Zone))
			return _zonasGeradas.TryGetValue(o.Zone.Hash, out ZonaGerada? viva) ? SistemaId.De(viva.NoEspaco.Pos) : null;
		if (o.Zone.Kind != ZoneKey.KindPremade) return null;
		foreach (PlanetaNoEspaco p in Espaco.PreFeitos())
			if (string.Equals(p.Nome, o.Zone.Name, StringComparison.OrdinalIgnoreCase)) return SistemaId.De(p.Pos);
		return null;
	}

	/// <summary>
	/// (2026-10-25) EM QUE ALCANCE DO SENSE `o` CAI PRA `eu` (1 a 5): na mesma zona, a vista (15 tiles), a regiao (60) e o planeta (a zona
	/// inteira -- no espaco, que e uma zona so pro universo, o sistema ou o universo); fora dela, o sistema (a mesma estrela) ou o universo. E a
	/// regua da lista da aba Sense (`SentidosDe`) e do convite da Genkidama (`ConvidarDoadoresG12`) -- uma so, pra as duas nao divergirem.
	/// </summary>
	internal byte AlcanceDoSense(ServerPlayer eu, ServerPlayer o)
	{
		if (o.Zone.Hash == eu.Zone.Hash)
		{
			ushort dist = DistanciaEmTiles(eu, o);
			if (dist <= Jandirus.Core.Skills.SenseEmNiveis.TilesDoCampoDeVisao) return AlcanceVisao;
			if (dist <= Jandirus.Core.Skills.SenseEmNiveis.TilesDaRegiao) return AlcanceRegiao;
			if (!Espaco.EhEspaco(eu.Zone)) return AlcancePlaneta;
		}
		return SistemaDe(eu) is { } meu && SistemaDe(o) is { } dele && dele == meu ? AlcanceSistema : AlcanceUniverso;
	}

	/// <summary>(2026-10-18) DE LONGE SO SE SENTE JOGADOR E CHEFE -- o NPC comum, so no campo de visao e na regiao.</summary>
	private static bool GenteOuChefe(ServerPlayer o) => !Gente.EhNpcDoMundo(o.Peer != null, o.Papel) || o.Papel?.EhChefe == true;

	// (2026-12-20, o pedido 476) G solicita uma leitura continua. O pedido nao faz varredura nem produz
	// resposta imediata. Mesmo muitos apertos no mesmo intervalo custam no maximo uma leitura no tique.
	private static void ReceberVisorScouter(ServerPlayer pl, NetDataReader r)
	{
		if (r.AvailableBytes != 5) return;
		bool ligado = r.GetBool();
		uint geracao = r.GetUInt();
		if (!ligado || !TemScouter(pl)) { FecharVisorScouter(pl); return; }
		if (pl.GeracaoVisorScouter == geracao) return;
		pl.GeracaoVisorScouter = geracao;
		pl.UltimaLeituraScouter = null;
	}

	private static void FecharVisorScouter(ServerPlayer pl)
	{
		pl.GeracaoVisorScouter = null;
		pl.UltimaLeituraScouter = null;
	}

	private void TickDoVisorScouter()
	{
		foreach (ServerPlayer pl in _byPeer.Values)
			if (PacoteDoVisorScouter(pl) is { } w)
				pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	// As duas listas trocam de lugar so quando a leitura muda. Sem ordenar, montar assinatura em texto
	// nem criar pacotes para repetir o que ja foi confirmado pelo canal confiavel.
	private List<Protocol.LeituraScouter> _varreduraScouter = [];

	private NetDataWriter? PacoteDoVisorScouter(ServerPlayer pl)
	{
		if (pl.GeracaoVisorScouter is not { } geracao) return null;
		if (!TemScouter(pl)) { FecharVisorScouter(pl); return null; }

		ulong zona = pl.Zone.Hash;
		LerNoScouter(pl, _varreduraScouter);
		var anterior = pl.UltimaLeituraScouter;
		if (anterior != null && pl.ZonaVisorScouter == zona && anterior.SequenceEqual(_varreduraScouter)) return null;

		NetDataWriter w = Protocol.Begin(Protocol.S2C.VisorScouter);
		w.PutVisorScouter(geracao, zona, _varreduraScouter);
		pl.ZonaVisorScouter = zona;
		pl.UltimaLeituraScouter = _varreduraScouter;
		_varreduraScouter = anterior ?? [];
		return w;
	}

	// A zona inteira, inclusive fora da camera e no espaco. O piso e medido sem a barra para que se
	// segurar nao esconda o corpo. Galinha, sapo, tartaruga e vaca tem de 1 a 5 de BP mesmo sem se esconder.
	private void LerNoScouter(ServerPlayer eu, List<Protocol.LeituraScouter> lista)
	{
		lista.Clear();
		if (!TemScouter(eu) || !_zones.TryGetValue(eu.Zone.Hash, out List<ServerPlayer>? zona)) return;
		foreach (ServerPlayer o in zona)
		{
			if (o == eu || o.ECadaver || EhCadaver(o) || HospedeEscondido(o) || EstaOculto(o.Id)) continue;
			if (EhAnimal(o) && Jandirus.Core.Stats.PoderEmUso.Escondido(o.Ficha)) continue;
			if (!EhAnimal(o) && !TemEnergiaQueSeSente(o)) continue;
			if (KiDivinoEscondido(o) || AndroideSemKi(o)) continue;
			if (NpcSemNomeNemLeituraDeTeste && !GenteOuChefe(o)) continue;

			double bp = Math.Round(o.Ficha.expressedBP, MidpointRounding.AwayFromZero);
			lista.Add(new(o.Id, o.Pos, Jandirus.Core.Stats.Scouter.Le(bp) ? bp : SemLeitura));
		}
	}

	/// <summary>Apenas a skill Sense. Ordem deterministica por alcance, distancia, nome e id para comparar o conteudo antes de enviar.</summary>
	private List<Protocol.PresencaState> SentidosDe(ServerPlayer eu)
	{
		if (!TemSense(eu)) return [];
		var achados = new List<(Protocol.PresencaState P, int Id)>();
		(int mx, int my) = TileDe(eu.Pos);
		List<ServerPlayer> zona = _zones.TryGetValue(eu.Zone.Hash, out List<ServerPlayer>? z) ? z : [];

		// (2026-10-18) OS CINCO NIVEIS -- ver o cabecalho e `SenseEmNiveis`.
		int nivel = NivelDoSense(eu);
		// O ALCANCE DE CADA UM sai do `AlcanceDoSense` (2026-10-25: o mesmo funil do convite da Genkidama). De longe (alem da regiao): o mesmo
		// sistema ou o universo -- e na zona do ESPACO (uma so pro universo inteiro) quem passa da regiao tambem, que la o "planeta" nao existe.
		var vistos = new HashSet<int>();

		// A MESMA ZONA: campo de visao (15 tiles) e regiao (60) com todo mundo, NPC inclusive -- o `current_area.contents` do DM; o planeta
		// (a zona inteira), so jogador e chefe -- o `player_list` do mesmo z, mais o chefe.
		foreach (ServerPlayer o in zona)
		{
			if (o == eu || o.ECadaver || !AchoAEnergia(eu, o)) continue;
			ushort dist = DistanciaEmTiles(eu, o);
			byte alcance = AlcanceDoSense(eu, o);
			if (alcance > nivel || (alcance > AlcanceRegiao && !GenteOuChefe(o))) continue;
			vistos.Add(o.Id);
			achados.Add((Presenca(eu, o, alcance, dist, mx, my), o.Id));
		}

		// AS OUTRAS ZONAS: o sistema (os planetas da mesma estrela e o espaco dela) e o universo -- so jogador e chefe, so o lugar (sem
		// coordenada nem distancia), e a razao dos BPs BASE (`D.BP/max(BP,1)`), como a galaxia do DM (`HtmlUI.dm:386-393`).
		if (nivel >= AlcanceSistema)
			foreach (ServerPlayer o in _players.Values)
			{
				if (o == eu || o.ECadaver || vistos.Contains(o.Id) || o.Zone.Hash == eu.Zone.Hash) continue;
				// (2026-10-31, o pedido 199) A SALA DO TEMPO E OUTRA DIMENSAO: de dentro dela o Sense nao alcanca ninguem de fora, e de fora
				// ninguem de dentro -- nem no nivel 5. Ver o cabecalho.
				if (!SenseCruzaASalaDeTeste && (SalaDoTempo.EhUmaSala(eu.Zone) || SalaDoTempo.EhUmaSala(o.Zone))) continue;
				// (2026-11-02, o pedido 224) ...E O CORPO DO MAJIN TAMBEM: quem esta absorvido nao e sentido de fora, nem sente pra fora.
				if (!SenseCruzaOInteriorDeTeste && (InteriorDoMajin.EhOInterior(eu.Zone) || InteriorDoMajin.EhOInterior(o.Zone))) continue;
				if (!GenteOuChefe(o) || !AchoAEnergia(eu, o)) continue;
				byte alcance = AlcanceDoSense(eu, o);
				if (alcance > nivel) continue;
				vistos.Add(o.Id);
				(string nome, string sig) = IdentidadePara(eu, o);
				achados.Add((new Protocol.PresencaState
				{
					Nome = nome, Assinatura = sig,
					Alcance = alcance,
					PoderRelativo = Porcento(o.Ficha.BP, eu.Ficha.BP),
					Bp = SemLeitura,
					Distancia = Protocol.DistanciaDesconhecida,
					Rumo = 0, X = -1, Y = -1,
					Zona = o.Zone.Name,
					Chefe = o.Papel?.EhChefe == true,
					Corpo = IdNoCartaoDoSense(o),
				}, o.Id));
			}

		return Ordenada(achados);
	}

	/// <summary>Uma presenca da MESMA zona (os tres primeiros alcances, e o espaco): razao de poder, nunca numero.</summary>
	private static Protocol.PresencaState Presenca(ServerPlayer eu, ServerPlayer o, byte alcance, ushort dist,
												   int mx, int my)
	{
		(string nome, string sig) = IdentidadePara(eu, o);
		(int ox, int oy) = TileDe(o.Pos);
		return new Protocol.PresencaState
		{
			Nome = nome, Assinatura = sig,
			Alcance = alcance,
			// CONTRA O PODER QUE QUEM LE COMPARA -- o proprio expresso, menos quando ele esta escondido (travado em 5,
			// uma constante: a razao contra ela seria o BP do outro com outra unidade). Ver `PoderQueSeCompara`.
			PoderRelativo = Porcento(o.Ficha.expressedBP, PoderQueSeCompara(eu)),
			// O SIGILO MORA NESTA LINHA: no modo Sense o BP absoluto NAO existe no pacote.
			Bp = SemLeitura,
			// `round(D.HP)` de um argumento e PISO no DM (ver a nota do `MandarCorpo`)
			// A VIDA NAO VAI. O DM da o `round(D.HP)% hp` a quem esta perto (`HtmlUI.dm:375`); o dono
			// pediu o contrario (2026-09-04: *"na tela de sense e do scouter nao deve aparecer a vida de
			// quem voce sente, somente o poder relativo/bp"*). Divergencia declarada: o registro nem
			// tem o campo, pra nenhuma tela poder mostrar por engano.
			Distancia = dist,
			Rumo = RumoDoDm(ox - mx, oy - my),
			X = -1, Y = -1,
			Zona = "",
			Chefe = o.Papel?.EhChefe == true,
			Corpo = IdNoCartaoDoSense(o),
		};
	}

	/// <summary>
	/// O NOME SO DE QUEM EU CONHECO -- `known_contact_list["[D.signature]"] || check_familiarity(D)`
	/// (`HtmlUI.dm:374`): as duas metades do DM leem a mesma lista de contatos, que aqui e o
	/// `Convivio.Conhece` -- a mesma lista que a aba People desenha. Desconhecido vai sem nome e com a
	/// assinatura (a tela escreve "??? (assinatura)"); quem nao tem identidade nenhuma (NPC) vai so "???".
	/// </summary>
	private static (string Nome, string Assinatura) IdentidadePara(ServerPlayer eu, ServerPlayer o)
	{
		// (2026-10-13) O NPC DIZ QUEM E: ele nao tem identidade pra esconder -- ver o cabecalho.
		if (!NpcSemNomeNemLeituraDeTeste && Gente.EhNpcDoMundo(o.Peer != null, o.Papel)) return (o.Name, "");

		string sig = o.Assinatura;
		return eu.Social.Conhece(sig) ? (o.Name, "") : ("", sig);
	}

	/// <summary>`round((a/max(b,1))*100, 1)` do DM: o `round(A, B)` do BYOND e o multiplo de B mais proximo -- inteiro.</summary>
	private static float Porcento(double a, double b) =>
		(float)Math.Round(a / Math.Max(b, 1) * 100, MidpointRounding.AwayFromZero);

	/// <summary>O `get_dist` do DM (distancia de tabuleiro entre turfs), ja portado pra fusao -- reusado, nao copiado.</summary>
	private static ushort DistanciaEmTiles(ServerPlayer a, ServerPlayer b) =>
		(ushort)Math.Clamp(Jandirus.Core.Social.Fusao.DistanciaEmTilesDoDm(a.Pos, b.Pos, ZoneCollision.TileSize), 0, ushort.MaxValue - 1);

	/// <summary>A celula do centro do corpo (a mesma conta do `DistanciaEmTilesDoDm`).</summary>
	private static (int X, int Y) TileDe(Vec2 p) =>
		((int)Math.Floor(p.X / (double)ZoneCollision.TileSize), (int)Math.Floor(p.Y / (double)ZoneCollision.TileSize));

	/// <summary>
	/// O `get_dir(src, D)` do BYOND, em oito pontos: ele JUNTA os dois eixos sempre que os dois diferem
	/// (20 tiles a leste e 1 ao norte e NORTHEAST), sem olhar a proporcao. O Y do port cresce pra BAIXO, e
	/// o NORTH do BYOND e y+1 -- por isso o norte aqui e `dy &lt; 0`. Indices de `Protocol.NomesDosRumos`.
	/// </summary>
	internal static byte RumoDoDm(int dx, int dy) => (Math.Sign(dx), Math.Sign(dy)) switch
	{
		(0, -1) => 1,    // N
		(1, -1) => 2,    // NE
		(1, 0) => 3,     // E
		(1, 1) => 4,     // SE
		(0, 1) => 5,     // S
		(-1, 1) => 6,    // SW
		(-1, 0) => 7,    // W
		(-1, -1) => 8,   // NW
		_ => 0,          // em cima de mim: "?"
	};

	private static List<Protocol.PresencaState> Ordenada(List<(Protocol.PresencaState P, int Id)> achados)
	{
		achados.Sort((a, b) =>
			a.P.Alcance != b.P.Alcance ? a.P.Alcance.CompareTo(b.P.Alcance)
			: a.P.Distancia != b.P.Distancia ? a.P.Distancia.CompareTo(b.P.Distancia)
			: string.CompareOrdinal(a.P.Nome, b.P.Nome) != 0 ? string.CompareOrdinal(a.P.Nome, b.P.Nome)
			: a.Id.CompareTo(b.Id));
		var lista = new List<Protocol.PresencaState>(achados.Count);
		foreach ((Protocol.PresencaState p, _) in achados) lista.Add(p);
		return lista;
	}
}
