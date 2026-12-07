namespace Jandirus.Server;

/// <summary>
/// (2026-12-06, o pedido 303) O PALCO DA BANCADA DA LINGUA (`--diaglingua`, `Client/RoboDaLingua.cs`) -- este arquivo nao roda bancada
/// nenhuma: e o que o robo do cliente precisa encomendar a AUTORIDADE pra fotografar a cena da chegada de um chefe com o jogo em ingles
/// (o dono: *"quando um boss aparece q o jogo fala "vegeta em earth""*). O resto e producao: o pacote, a cena e a linha do lugar.
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// A CENA DA CHEGADA, pelo anuncio de producao (`AnunciarChegadaDoChefe`), com o proprio corpo <paramref name="id"/> no papel do chefe
	/// (o retrato e o dele) e a <paramref name="frase"/> da chegada. Devolve o nome do planeta que foi no pacote (o de catalogo ou o
	/// batizado); vazio se o corpo nao existe.
	/// </summary>
	internal string ChegadaDoChefeDeTeste(int id, string planeta, string frase)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return "";
		AnunciarChegadaDoChefe(pl, planeta, frase);
		return NomeDoPlaneta(planeta);
	}
}
