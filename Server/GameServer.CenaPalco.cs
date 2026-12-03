using Jandirus.Core.Combat;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// O PALCO DA `--diagcena` (`Client/RoboDeCena.cs`, 2026-11-17, o pedido 237): SEM POVO, E O VIZINHO QUE PROVA ISSO.
///
/// A `--diagcena` conta o que esta PLANTADO no mundo durante uma cinematica -- cratera, nuvem de poeira, quadrado marrom -- e nao o
/// que a cena pediu. Um habitante treinando ao lado planta as mesmas coisas, e a regua reprovava a cena pela briga do vizinho (5 das
/// 5 rodadas de 2026-11-16/17 com um par em `Sparring` no log, nenhuma das 7 sem ele). O robo passou a esvaziar a zona antes de cada
/// cena, e o que prova que a limpeza LIMPA e o vizinho: um corpo posto de proposito no palco tem que ter saido do mundo quando ela
/// volta.
///
/// OS TIROS DE QUEM SAI VAO JUNTO. O `RemoverNpc` tira o corpo e deixa o tiro dele voando; sem dono o tiro nao fere ninguem, mas
/// ESTOURA no fim do voo -- abre cratera e estraga o cenario (`Estourar`), que e o que esta bancada conta. Na rodada c16 o Rei e o
/// Principe Vegeta sairam do palco no meio da briga, e a cena seguinte (a do `legendary`), que comecou com o chao inteiro e sem
/// ninguem na zona, ganhou uma cratera aos 4,5 s e um quadrado marrom. O vizinho sai com uma esfera na mao, e ela tem de sumir
/// com ele.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// O PALCO SEM POVO, NA ZONA INTEIRA: todo corpo sem cliente da zona do robo sai do mundo (`RemoverNpc`), e depois deles todo
	/// tiro que ficou sem dono (`PalcoC_ApagarOsTirosSemDono`). A limpeza do `--diaglimite` (`PalcoL_SemPovo`) tira quem esta a
	/// menos de 30 tiles, que basta pra um tiro; uma cena dura ate 31 s, e quem treina mais longe chega andando. A manutencao do
	/// povoamento so repoe o vilarejo de 5 em 5 minutos. Devolve quantos sairam.
	/// </summary>
	internal int PalcoC_SemPovo(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return 0;
		List<ServerPlayer> povo = ZoneList(pl.Zone.Hash).Where(o => o.Peer == null && o != pl).ToList();
		foreach (ServerPlayer o in povo) RemoverNpc(o);
		PalcoC_ApagarOsTirosSemDono(pl.Zone.Hash);
		return povo.Count;
	}

	/// <summary>
	/// Tira da zona todo tiro cujo dono ja nao esta no mundo -- os de quem a limpeza acabou de tirar e os que ja voavam sem dono (o
	/// NPC que morreu ou foi embora com o tiro no ar). Pela morte seca do `LimparProjeteisDeUmDono`, a de quem troca de zona, que
	/// avisa o cliente.
	/// </summary>
	private void PalcoC_ApagarOsTirosSemDono(ulong hash)
	{
		List<int> donos = ProjeteisDaZona(hash).Where(p => p.Vivo && !_players.ContainsKey(p.Dono)).Select(p => p.Dono).Distinct().ToList();
		foreach (int dono in donos) LimparProjeteisDeUmDono(dono, hash);
	}

	/// <summary>
	/// Poe um corpo de bancada parado a <paramref name="tiles"/> do robo, na zona dele (o `Forjar` da `--desejoteste`: sem cliente,
	/// sem cerebro) -- a leste, ou a oeste quando o leste cai fora do mapa. Devolve o id dele -- zero se o robo nao esta no mundo.
	/// </summary>
	internal int PalcoC_Vizinho(int id, int tiles)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return 0;
		float passo = tiles * ZoneCollision.TileSize;
		if (MapaDaZonaOuCatalogo(pl.Zone) is { } chao && pl.Pos.X + passo >= chao.Width * ZoneCollision.TileSize) passo = -passo;
		return Forjar("bancada: vizinho", pl.Pos + new Vec2(passo, 0), pl.Zone, "bancada_vizinho").Id;
	}

	/// <summary>
	/// O vizinho de bancada fica com uma esfera NA MAO -- inerte: nao anda, nao colide e nao estoura, so o prazo dela corre
	/// (`Projetil.Inerte`). E o tiro que a limpeza tem de levar junto com o corpo. Devolve se a esfera nasceu.
	/// </summary>
	internal bool PalcoC_VizinhoAtira(int idDoVizinho)
	{
		if (!_players.TryGetValue(idDoVizinho, out ServerPlayer? vizinho)) return false;
		var receita = new ReceitaDeProjetil { Tipo = TipoDeProjetil.Guided, BaseDano = 15, Velocidade = 1, AlcanceTiles = 30, Nome = "Esfera de bancada" };
		Projetil esfera = Disparar(vizinho, receita, deOnde: vizinho.Pos, verbo: "Guided_Ball", naMao: true);
		if (!esfera.Vivo) return false;
		esfera.Inerte = true;
		esfera.VidaRestante = 120;
		return true;
	}

	/// <summary>Quantos tiros vivos a zona do robo tem cujo dono ja nao esta no mundo; -1 se o robo nao esta.</summary>
	internal int PalcoC_TirosSemDono(int id) =>
		_players.TryGetValue(id, out ServerPlayer? pl)
			? ProjeteisDaZona(pl.Zone.Hash).Count(p => p.Vivo && !_players.ContainsKey(p.Dono))
			: -1;

	/// <summary>Este corpo ainda esta no mundo?</summary>
	internal bool PalcoC_NoMundo(int idDoCorpo) => _players.ContainsKey(idDoCorpo);
}
