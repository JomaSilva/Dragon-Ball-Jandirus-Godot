namespace Jandirus.Server;

/// <summary>
/// O PALCO DO ROBO `--diagrankpg` (2026-12-05, o pedido 290) -- o que o robo da aba Cargos precisa saber e desfazer no servidor deste
/// processo: se o host e membro da Patrulha (a verdade do servidor, pra separar "a aba nao mudou" de "o verbo nao chegou") e a saida pelo
/// MESMO verbo do jogo, pro comeco limpo e pra devolver a pasta da bancada como estava. O poder de quem entra e o do `CargoDaPatrulhaPalco`.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>O host e membro da Patrulha agora (na ficha gravada)?</summary>
	internal bool PalcoRankPG_Membro(int id) => _players.TryGetValue(id, out ServerPlayer? pl) && MembroDaPatrulha(pl);

	/// <summary>O host sai da Patrulha pelo verbo de producao (o mesmo do botao "Sair da Patrulha"), se for membro.</summary>
	internal void PalcoRankPG_Sair(int id)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl) && MembroDaPatrulha(pl)) Verbo(pl, VerboSair, "");
	}
}
