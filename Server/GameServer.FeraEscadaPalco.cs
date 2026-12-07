using Jandirus.Core.Forms;

namespace Jandirus.Server;

/// <summary>
/// O PALCO DA `--diagferaescada` (`Client/RoboDoMacacoQueNaoSobe.cs`, 2026-12-06, o pedido 301): o macaco gigante que nao se transforma, NA
/// TELA. O robo e o jogador do host; o palco so poe o corpo na condicao de cada foto -- o Lendario Primal da bancada de servidor (`FeMontar`,
/// `GameServer.FeraEscadaTeste.cs`: a classe do relato do dono, com o Type C dela ja assumido) e a fera pelo `VirarFera` de producao. Quem
/// tenta subir e o que o robo aperta: o C duplo, pelo teclado de verdade.
///
/// O CEU E O DO PLANETA DO CORPO, e nao o da Terra: o berco do Saiyajin sai com a classe sorteada (a Terra ou Vegeta), e cada planeta tem a
/// propria hora e a propria lua. O meio-dia e a lua cheia vem pelas duas funcoes de producao do admin (`AdminMeioDia`, `AdminLuaCheia`),
/// que procuram no relogio do lugar do corpo -- e dizem no chat o que fizeram. O clima e o ceu aberto cravado pelo `ForcarClima`.
///
/// A CADEIA DE SAGAS FICA FORA DESTE PROCESSO (o palco esvazia a `_cadeia`): o corpo da bancada tem BP de sobra, bate o marco do Freeza no
/// primeiro segundo, e o ceu adiantado ate a lua cheia vira os dias da chegada dele -- quantos, depende da fase da lua na hora em que a
/// bancada roda. Com a cadeia vazia o `TickDasSagas` sai na primeira linha, e a foto nao depende disso.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// A FRACAO DO TANQUE em que o palco deixa o Ki antes de cada gesto e ate a foto de cima. Abaixo do cheio de proposito: o C e tambem a
	/// tecla de reunir energia, e com o Ki no teto o primeiro toque ja ultrapassa o tanque ("a energia passa do que o corpo comporta") --
	/// a sobrecarga machuca, e a foto saia com o corpo atordoado. Com folga, os dois toques so enchem um pouco do tanque, calados.
	/// </summary>
	private const double KiDaFotoFE = 0.8;

	/// <summary>
	/// O CORPO DAS FOTOS: o Lendario Primal da bancada de servidor, na base e sem fera, ao MEIO-DIA do planeta dele e de ceu aberto (a foto
	/// de cima e de dia), num mundo sem cadeia de sagas. A ficha lenta sai de novo (a classe mudou).
	/// </summary>
	internal bool PalcoFE_Montar(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		_cadeia = [];
		FeMontar(pl, Oozaru.ClasseLegendaryPrimal, Oozaru.LinhagemPrimal, "primal_c_type", "primal_legendary");
		AdminMeioDia(pl);
		// o ceu aberto, cravado (o `Limpo` com prazo e forca 1, como nas outras bancadas de foto): a fumaca sorteada de Vegeta escurecia o
		// meio-dia da foto de cima quase ate a noite
		ForcarClima(PlanetaDoCorpo(pl), Jandirus.Core.World.TipoDeClima.Limpo, 3600, 1, "bancada do macaco que nao sobe");
		pl.Ficha.Ki = pl.Ficha.MaxKi * KiDaFotoFE;
		pl.SigAtributos = "";
		return true;
	}

	/// <summary>
	/// O KI DA FOTO (<see cref="KiDaFotoFE"/> do tanque): a forma cobra pontos de Ki por segundo (o pedido 93), e os do recem-criado acabavam
	/// antes de a foto do Type C sair (a forma se desfazia em menos de 2 s). O robo chama isto antes de cada gesto e a cada quadro ate a
	/// foto de cima.
	/// </summary>
	internal void PalcoFE_KiDaFoto(int id)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl)) pl.Ficha.Ki = pl.Ficha.MaxKi * KiDaFotoFE;
	}

	/// <summary>
	/// A FERA pelo `VirarFera` de producao, com o corpo na base e a LUA CHEIA DO PLANETA DELE NO ALTO, de noite: sem a lua no ceu o tique da
	/// fera a desfaz na volta seguinte ("a lua se foi, e com ela a besta."). A cena dela (os 4 s em que todo gesto de forma e ignorado) o
	/// robo espera no relogio de verdade.
	/// </summary>
	internal void PalcoFE_VirarFera(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return;
		FeSairDaFera(pl);
		AdminLuaCheia(pl);
		VirarFera(pl, FormaOozaru.Regular);
		pl.Ficha.Ki = pl.Ficha.MaxKi * KiDaFotoFE;
	}

	/// <summary>Se o corpo ainda esta dentro de uma cena de forma (o portao do pedido 267 ignora o C enquanto ela corre).</summary>
	internal bool PalcoFE_EmCena(int id) => _players.TryGetValue(id, out ServerPlayer? pl) && EmCena(pl);

	/// <summary>Se o corpo esta de pe: nem nocauteado, nem morto (a foto de um corpo caido nao mostra a forma).</summary>
	internal bool PalcoFE_DePe(int id) => _players.TryGetValue(id, out ServerPlayer? pl) && !pl.Ficha.KO && !pl.Ficha.dead;

	/// <summary>O RETRATO do corpo no servidor: o degrau da escada, a fera e os dois multiplicadores que a fera e a forma disputavam.</summary>
	internal (string Forma, FormaOozaru Fera, double Ssj, double Gigante) PalcoFE_Retrato(int id) =>
		_players.TryGetValue(id, out ServerPlayer? pl) ? (pl.Forma.Atual, pl.Oozaru, pl.Ficha.ssjBuff, pl.Ficha.giantFormbuff) : ("?", FormaOozaru.Nao, 0, 0);

	/// <summary>Sem fera e na base, pelos caminhos de producao (o `DesfazerOozaru` e o "voltar ao normal").</summary>
	internal void PalcoFE_ABase(int id)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl)) FeSairDaFera(pl);
	}
}
