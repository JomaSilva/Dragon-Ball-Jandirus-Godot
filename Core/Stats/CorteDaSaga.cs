namespace Jandirus.Core.Stats;

/// <summary>
/// (2026-12-06, o pedido 300) O CORTE DOS GANHOS DE PODER E DO SERVIDOR, LIGADO A SAGA. O dono: *"vamos colocar esse corte pre ssj linkado a
/// saga do server, entao no inicio pre saga freeza todos vao ter o corte q comentei, apos derrotar vegeta na terra, os ganhos voltam ao normal
/// sem corte, adicione a opcao do adm pode mudar tb o valor do corte (vai ter como ele escolher a % dos ganhos ate derrota de vegeta, o padrao
/// sendo 1%)"*.
///
/// Do pedido 297 (a mesma data) ficou o lugar do corte -- a base de TODO ganho de poder (`Fighter.BpGainBase`) -- e saiu o criterio: ele
/// era de cada personagem (ate o nivel do SSJ1 de cada um) e passou a ser um so pro servidor inteiro. ENQUANTO A SAGA NAO PASSOU DA DERROTA DO
/// VEGETA NA TERRA (`Sagas.PassouDoVegeta`), todo corpo -- jogador ou NPC, de qualquer raca, transformado ou nao -- ganha a porcentagem
/// daqui; depois, o ganho inteiro.
///
/// DOIS NUMEROS, DOIS DONOS: a porcentagem e do ADMIN (o verb `admin_ganho_da_saga`, gravada no `servidor.json`); o <see cref="Ligado"/> e
/// do SERVIDOR, que o deriva do estado das sagas (`GameServer.AtualizarOCorteDaSaga`) -- ninguem o grava em disco. SEM SERVIDOR (o
/// console, o TrainBench, uma bancada do Core) o corte nasce DESLIGADO: quem mede ganho fora do jogo mede o ganho inteiro.
/// </summary>
public static class CorteDaSaga
{
	/// <summary>O padrao do dono: 1% dos ganhos (os 100x menos do pedido 297).</summary>
	public const double PorcentoPadrao = 1;

	/// <summary>O que o admin pode escolher: de 0,01% a 100% (100% = sem corte nenhum).</summary>
	public const double PorcentoMinimo = 0.01, PorcentoMaximo = 100;

	/// <summary>As casas da porcentagem guardada: as mesmas que o admin le na aba e no chat (`GameServer.PorcentoEscrito`, "0.####").</summary>
	public const int Casas = 4;

	/// <summary>A porcentagem dos ganhos enquanto o corte vale. So o <see cref="Mudar"/> escreve.</summary>
	public static double Porcento { get; private set; } = PorcentoPadrao;

	/// <summary>
	/// O servidor esta ANTES da derrota do Vegeta na Terra. No jogo, escrito pelo `GameServer.AtualizarOCorteDaSaga` e so por ele (a bancada
	/// `--ganhoteste` o escreve na mao pra medir a carga das sagas).
	/// </summary>
	public static bool Ligado;

	// (2026-12-16, o pedido 407) A curva de treino so entra quando a saga passou do Vegeta, mesmo com corte de 100%.
	public static bool DepoisDeVegeta;

	/// <summary>O fator da base de todo ganho de poder: a porcentagem enquanto o corte vale, 1 depois.</summary>
	public static double Fator => Ligado ? Porcento / 100 : 1;

	/// <summary>
	/// A porcentagem nova, se couber no intervalo. Devolve se mudou (o numero recusado nao toca em nada). O NUMERO GUARDADO E O QUE O ADMIN LE:
	/// "0,123456" valia 0,123456 com a aba e o chat dizendo 0,1235 -- ele entra com as <see cref="Casas"/> da escrita (o intervalo e conferido
	/// antes, no numero digitado, e o arredondamento nao sai dele).
	/// </summary>
	public static bool Mudar(double porcento)
	{
		if (!(porcento >= PorcentoMinimo && porcento <= PorcentoMaximo)) return false;
		Porcento = Math.Round(porcento, Casas);
		return true;
	}
}
