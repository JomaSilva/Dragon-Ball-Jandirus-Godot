using Jandirus.Core.Skills;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-07, o pedido 312) A JANELA DE ESCOLHA DAS SKILLS. O dono: "Telepathy e outras skills como na imagem n estao funcionando
/// como deveriam". O aperto nu de Telepathy, Observe, Expand_Body, DirectSSJ, Magic_Words, Restore_Youth, Instant_Transmission,
/// Study_Other, Focus_Skill e Write_Teachings listava no chat e mandava DIGITAR `Skill:argumento` -- e o chat do port nao digita
/// verbo: o texto vira fala. Agora a linha que mandava digitar sai, as linhas informativas ficam, e vai uma JANELA
/// (<see cref="Protocol.S2C.EscolhaDaTecnica"/>) com um botao por escolha; o clique volta pelo mesmo `C2S.Habilidade` de sempre.
///
/// O `S2C.Escolhas` da interacao nao serve: leva so textos (sem rotulo x pedido, sem detalhe, sem pergunta), volta pelo `SendVerbo`
/// e tem ouvintes globais no cliente (o menu E, a aba Other) que remontariam com a lista da Telepathy.
/// </summary>
public partial class GameServer
{
	/// <summary>A BANCADA ESCUTA A JANELA (corpo forjado nao tem Peer). Nula em jogo.</summary>
	internal static List<(int Quem, EscolhaDeTecnica Escolha)>? EscutaDaEscolha;

	/// <summary>
	/// O CORPO DE PALCO QUE CONTA COMO MENTE (a Telepathy e o Study_Other so listam quem tem dono, e o corpo forjado nao tem Peer).
	/// Nulo em jogo.
	/// </summary>
	internal static HashSet<int>? MentesDoPalcoDeTeste;

	// (2026-12-18, o pedido 430) Uma confirmacao de uso unico. O pedido antigo com nome de corpo nao inicia a cena.
	private void EscolherEvolucaoDoDemonio(ServerPlayer pl, string pedido)
	{
		int anterior = pl.CorpoDemonioAConfirmar;
		pl.CorpoDemonioAConfirmar = 0;
		if (!PodeEvoluirDemonio(pl))
		{
			Avisar(pl, "Você não pode evoluir neste corpo.");
			return;
		}

		const int corpo = Jandirus.Core.Races.EvolucaoDemonio.PrimeiroCorpo;
		if (pedido.Length == 0)
		{
			pl.CorpoDemonioAConfirmar = corpo;
			MandarEscolhaDeTecnica(pl, new EscolhaDeTecnica("evoluir", "Confirmar evolução",
				"A mudança é permanente e concede 1 milhão de BP base. Feche para cancelar.", false,
				[OpcaoDeTecnica.Simples("Confirmar", "Janemba", "evoluir:sim", detalheCru: true)]), "Confirme a evolução para Janemba.");
			return;
		}
		if (pedido == "sim" && anterior == corpo)
		{
			IniciarEvolucaoDoDemonio(pl, corpo);
			return;
		}
		Avisar(pl, "Abra Evoluir novamente para confirmar.");
	}

	/// <summary>A janela vai pra quem apertou, e uma linha no chat diz onde ela esta (o primeiro aperto continua respondendo).</summary>
	private void MandarEscolhaDeTecnica(ServerPlayer pl, EscolhaDeTecnica e, string aviso)
	{
		EscutaDaEscolha?.Add((pl.Id, e));
		if (pl.Peer != null)
		{
			NetDataWriter w = Protocol.Begin(Protocol.S2C.EscolhaDaTecnica);
			FioDaEscolha.Escrever(w, e);
			pl.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}
		Avisar(pl, aviso);
	}

	/// <summary>O aviso de sempre: `escolha na janela de {titulo}.`</summary>
	private void MandarEscolhaDeTecnica(ServerPlayer pl, EscolhaDeTecnica e) =>
		MandarEscolhaDeTecnica(pl, e, string.Format("escolha na janela de {0}.", e.Titulo));

	/// <summary>O alvo que o botao manda: `#123` -> 123. Qualquer outra coisa (o nome digitado de sempre) -> nulo.</summary>
	private static int? IdDoPedido(string arg) =>
		arg.Length > 1 && arg[0] == '#'
		&& int.TryParse(arg.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id)
			? id : null;
}
