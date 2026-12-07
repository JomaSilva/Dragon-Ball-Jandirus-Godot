using System.Globalization;
using System.Text.Json;
using Godot;
using CorteDaSaga = Jandirus.Core.Stats.CorteDaSaga;

namespace Jandirus.Server;

/// <summary>
/// ============================ OS GANHOS ATE A DERROTA DO VEGETA NA CONFIGURACAO DO SERVIDOR (2026-12-06, o pedido 300) ============================
/// O dono: *"vamos colocar esse corte pre ssj linkado a saga do server, ... adicione a opcao do adm pode mudar tb o valor do corte (vai ter como
/// ele escolher a % dos ganhos ate derrota de vegeta, o padrao sendo 1%)"*. O numero mora em `Core/Stats/CorteDaSaga.cs` (quem liga e desliga o
/// corte pelo estado das sagas e o `AtualizarOCorteDaSaga`, e nao este arquivo); aqui ficam as portas DELE, no molde dos custos do Outro Mundo
/// (`GameServer.CustosDoAlem.cs`):
///   * o ARQUIVO: o `servidor.json` (o mesmo do modo das racas e dos custos) guarda a porcentagem, e o boot a le (<see cref="CarregarGanhoDaSaga"/>).
///     O arquivo de antes desta data nao tem o campo e le o padrao do dono, 1%; o numero fora de 0,01..100 (o arquivo editado a mao) tambem,
///     com aviso no log;
///   * o VERB da aba Admin e do `/sagagain` (<see cref="VerboDoGanhoDaSaga"/>): sem argumento responde o numero e se o corte vale agora; com um
///     numero (virgula ou ponto), muda, grava o arquivo, avisa os admins e escreve no log do servidor; o numero ruim e recusado com o intervalo;
///   * a RESPOSTA pro cartao da aba Admin vai pelas escolhas (`S2C.Escolhas`, a mesma resposta das sagas): "porcento|1" com o corte valendo
///     agora, "porcento|0" sem, o numero em cultura invariante. Sem pacote novo -- e por isso sem mexer na impressao digital do protocolo.
/// ==================================================================================================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>O verb da aba Admin: `admin_ganho_da_saga` (o numero de agora) ou `admin_ganho_da_saga N` (muda). Cabe nas 24 letras do fio.</summary>
	internal const string VerboDoGanhoDaSaga = "admin_ganho_da_saga";

	/// <summary>O numero deste processo ja foi lido do arquivo? Antes disso, gravar o modo das racas ou os custos nao pode escrever o padrao por cima dele.</summary>
	private static bool _ganhoDaSagaLido;

	private static readonly CultureInfo PtBrDoGanhoDaSaga = CultureInfo.GetCultureInfo("pt-BR");

	/// <summary>Uma porcentagem como o admin a le, na aba e no chat: "1", "2,5", "0,01".</summary>
	internal static string PorcentoEscrito(double porcento) => porcento.ToString("0.####", PtBrDoGanhoDaSaga);

	/// <summary>
	/// O numero gravado neste `servidor.json` (o padrao, sem o arquivo ou sem o campo). Fora do intervalo do admin (o arquivo editado a mao com o
	/// servidor desligado): o padrao, com aviso no log -- o numero recusado nao vale, e o que valia antes tambem nao.
	/// </summary>
	private static void CarregarGanhoDaSaga(string caminho)
	{
		ConfiguracaoDoServidor c = new();
		try
		{
			if (File.Exists(caminho)) c = JsonSerializer.Deserialize<ConfiguracaoDoServidor>(File.ReadAllText(caminho)) ?? new();
		}
		catch (Exception e) { GD.PushWarning($"[server] {NomeDoArquivoDoServidor} ilegivel ({e.Message}) -- os ganhos ate a derrota do Vegeta ficam no padrao"); }
		if (!CorteDaSaga.Mudar(c.PorcentoDosGanhosAteOVegeta))
		{
			GD.PushWarning($"[server] {NomeDoArquivoDoServidor}: {c.PorcentoDosGanhosAteOVegeta.ToString(CultureInfo.InvariantCulture)}% dos ganhos ate a "
						   + "derrota do Vegeta esta fora de 0.01 a 100 -- fica o padrao, 1%");
			CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);
		}
		_ganhoDaSagaLido = true;
		GD.Print($"[server] ganhos ate a derrota do Vegeta na Terra: {PorcentoEscrito(CorteDaSaga.Porcento)}%");
	}

	/// <summary>O `admin_ganho_da_saga` -- ver o cabecalho deste arquivo.</summary>
	private void AdminGanhoDaSaga(ServerPlayer adm, string arg)
	{
		string v = arg.Trim();
		if (v.Length == 0)
		{
			Avisar(adm, FraseDoGanhoDaSaga());
			MandarGanhoDaSaga(adm);
			return;
		}
		if (!double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double porcento) || !CorteDaSaga.Mudar(porcento))
		{
			Avisar(adm, $"[admin] porcentagem inválida: '{v}' (de 0,01 a 100, como 1 ou 0,5)");
			return;
		}

		GravarConfiguracaoDoServidor();
		string escrito = PorcentoEscrito(CorteDaSaga.Porcento);
		GD.Print($"[server] ganhos ate a derrota do Vegeta na Terra: {escrito}% (por {adm.Name}, {adm.Conta})");
		string aviso = $"[admin] {adm.Name} mudou os ganhos de poder até a derrota do Vegeta na Terra para {escrito}%.";
		foreach (ServerPlayer o in Jogadores)
			if (EhAdmin(o)) Avisar(o, aviso);
		if (!Jogadores.Contains(adm)) Avisar(adm, aviso);
		MandarGanhoDaSaga(adm);   // o cartao de quem mudou; os outros admins leem a mudanca no chat
	}

	/// <summary>O que o admin le ao perguntar: o numero e se o corte vale agora (o servidor antes da derrota do Vegeta, `CorteDaSaga.Ligado`).</summary>
	private static string FraseDoGanhoDaSaga() =>
		$"[admin] ganhos de poder até a derrota do Vegeta na Terra: {PorcentoEscrito(CorteDaSaga.Porcento)}% -- "
		+ (CorteDaSaga.Ligado ? "o corte está valendo agora (o Vegeta ainda não foi derrotado)." : "o corte não está valendo agora: os ganhos estão inteiros.");

	/// <summary>O numero pro cartao da aba Admin, pelas escolhas: "porcento|1" com o corte valendo agora, "porcento|0" sem.</summary>
	private void MandarGanhoDaSaga(ServerPlayer pl) =>
		MandarEscolhas(pl, VerboDoGanhoDaSaga, [$"{CorteDaSaga.Porcento.ToString(CultureInfo.InvariantCulture)}|{(CorteDaSaga.Ligado ? 1 : 0)}"]);
}
