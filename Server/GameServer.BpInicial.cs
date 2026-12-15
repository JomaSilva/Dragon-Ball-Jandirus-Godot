using System.Text.Json;
using Godot;

namespace Jandirus.Server;

/// <summary>
/// ============================ O BP INICIAL DE RACA E CLASSE NA CONFIGURACAO DO SERVIDOR (2026-12-08, o pedido 323) ============================
/// O dono: *"e adicione uma opcao na aba de adm q desativa ou ativa bp inicial de racas e classes, assim ao desat
/// ivar TODO MUNDO comeca com 10 de bp n importa a classe ou raca"*. LIGADO (o padrao, o jogo de antes): cada personagem novo nasce com o BP que a semente da raca e
/// da classe dele sorteia (`Genome.StartingBp`). DESLIGADO: todo personagem que NASCER depois nasce com 10 -- o Lendario, o Frost Demon mutante
/// e o filho (a heranca dos pais fica de fora) tambem; o eco da reencarnacao continua por cima (ele e o BP de quem reencarnou, e nao o da raca).
/// Quem ja existe nao muda, e os NPCs tambem nao (eles nascem pelo `Birth.Nascer` direto). As portas, no molde dos ganhos ate a derrota do
/// Vegeta (`GameServer.GanhoDaSaga.cs`):
///   * o ARQUIVO: o `servidor.json` guarda o bit (<see cref="CarregarBpInicial"/>); o arquivo de antes desta data nao tem o campo e le ligado;
///   * o VERB da aba Admin e do `/bpinicial` (<see cref="VerboDoBpInicial"/>): sem argumento responde se esta ligado; "1" liga, "0" desliga,
///     grava o arquivo, avisa os admins e escreve no log do servidor; outro valor e recusado;
///   * a RESPOSTA pro cartao da aba Admin vai pelas escolhas: "1" ligado, "0" desligado. Sem pacote novo.
/// O bit vale no `GameServer.Nascer`, a porta unica do personagem novo.
/// ==================================================================================================================================================
/// </summary>
public partial class GameServer
{
	/// <summary>O verb da aba Admin: `admin_bp_inicial` (pergunta), `admin_bp_inicial 1` (liga) ou `admin_bp_inicial 0` (desliga).</summary>
	internal const string VerboDoBpInicial = "admin_bp_inicial";

	/// <summary>O BP com que todo personagem novo nasce com o BP inicial de raca e classe DESLIGADO.</summary>
	internal const double BpDeQuemNasceSemSemente = 10;

	/// <summary>Ligado: o personagem novo nasce com o BP da raca e da classe. Lido do `servidor.json` no boot.</summary>
	internal static bool BpInicialDeRacaEClasse { get; private set; } = true;

	/// <summary>O bit deste processo ja foi lido do arquivo? Antes disso, gravar o arquivo nao pode escrever o padrao por cima dele.</summary>
	private static bool _bpInicialLido;

	/// <summary>O bit gravado neste `servidor.json` (ligado, sem o arquivo ou sem o campo).</summary>
	private static void CarregarBpInicial(string caminho)
	{
		ConfiguracaoDoServidor c = new();
		try
		{
			if (File.Exists(caminho)) c = JsonSerializer.Deserialize<ConfiguracaoDoServidor>(File.ReadAllText(caminho)) ?? new();
		}
		catch (Exception e) { GD.PushWarning($"[server] {NomeDoArquivoDoServidor} ilegivel ({e.Message}) -- o BP inicial de raca e classe fica ligado"); }
		BpInicialDeRacaEClasse = c.BpInicialDeRacaEClasse;
		_bpInicialLido = true;
		GD.Print($"[server] BP inicial de raca e classe: {(BpInicialDeRacaEClasse ? "ligado" : "desligado (todo personagem novo nasce com 10)")}");
	}

	/// <summary>O `admin_bp_inicial` -- ver o cabecalho deste arquivo.</summary>
	private void AdminBpInicial(ServerPlayer adm, string arg)
	{
		string v = arg.Trim();
		if (v.Length == 0)
		{
			Avisar(adm, FraseDoBpInicial());
			MandarBpInicial(adm);
			return;
		}
		if (v is not ("1" or "0"))
		{
			Avisar(adm, $"[admin] valor inválido: '{v}' (1 liga, 0 desliga)");
			return;
		}

		BpInicialDeRacaEClasse = v == "1";
		GravarConfiguracaoDoServidor();
		GD.Print($"[server] BP inicial de raca e classe: {(BpInicialDeRacaEClasse ? "ligado" : "desligado")} (por {adm.Name}, {adm.Conta})");
		string aviso = BpInicialDeRacaEClasse
			? $"[admin] {adm.Name} ligou o BP inicial de raça e classe: cada personagem novo nasce com o BP da raça e da classe dele."
			: $"[admin] {adm.Name} desligou o BP inicial de raça e classe: todo personagem novo nasce com 10 de BP, qualquer que seja a raça ou a classe.";
		foreach (ServerPlayer o in Jogadores)
			if (EhAdmin(o)) Avisar(o, aviso);
		if (!Jogadores.Contains(adm)) Avisar(adm, aviso);
		MandarBpInicial(adm);   // o cartao de quem mudou; os outros admins leem a mudanca no chat
	}

	/// <summary>O que o admin le ao perguntar.</summary>
	private static string FraseDoBpInicial() => BpInicialDeRacaEClasse
		? "[admin] BP inicial de raça e classe: ligado -- cada personagem novo nasce com o BP da raça e da classe dele."
		: "[admin] BP inicial de raça e classe: desligado -- todo personagem novo nasce com 10 de BP, qualquer que seja a raça ou a classe.";

	/// <summary>O bit pro cartao da aba Admin, pelas escolhas: "1" ligado, "0" desligado.</summary>
	private void MandarBpInicial(ServerPlayer pl) => MandarEscolhas(pl, VerboDoBpInicial, [BpInicialDeRacaEClasse ? "1" : "0"]);
}
