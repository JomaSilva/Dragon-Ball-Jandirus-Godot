using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// O PALCO DA `--diagtrilhabicho` (`Client/RoboDaTrilhaDoBicho.cs`, 2026-12-05, o pedido 287): o robo e um cliente no mesmo processo
/// do servidor (`--host`), e estas portas poem o bicho e o boneco no campo, ARREMESSAM pela porta de producao (`Arremessar`, a do
/// golpe que joga longe), mandam uma marca pela porta unica de decalque (`MandarDecalque`) e tiram os corpos do mundo. O que se mede
/// e a tela -- onde o rastro nasce em relacao ao corpo desenhado --, e tudo o que leva o rastro ate la e de producao.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Os corpos que este palco pos no mundo, por id -- e o que a limpeza tira.</summary>
	private readonly List<int> _corposDaTrilha = [];

	/// <summary>
	/// UM BICHO MANSO NO PONTO, pela porta de todo NPC (`NascerNpc`). Ele fica QUIETO: sai do registro da fauna, e bicho sem registro
	/// "fica parado" (`GuiarOAnimal`) -- sem pasto, sem presa e sem o tique de 1 Hz que devolve ao estoque o bicho de planeta sem fauna
	/// ou longe de gente. Um bicho andando sozinho mudaria o caminho que o robo mede. Sem especie mansa, a primeira que houver.
	/// Devolve o id e o molde da especie; id zero quando nada nasceu.
	/// </summary>
	internal (int Id, string Especie) PalcoTB_Bicho(int id, Vec2 onde)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return (0, "");
		List<MoldeDeNpc> especies = Especies();
		MoldeDeNpc? molde = especies.Find(m => !m.Animal!.Bravo) ?? especies.FirstOrDefault();
		if (molde == null || NascerNpc(molde.Id, pl.Zone, onde, ++_lugarDosAnimais) is not { } bicho) return (0, "");
		_animais.Remove(bicho.Id);
		_corposDaTrilha.Add(bicho.Id);
		return (bicho.Id, molde.Id);
	}

	/// <summary>Um corpo de bancada no ponto (o `Forjar` da `--desejoteste`: Humano, sem cliente e sem cerebro), na zona do robo.</summary>
	internal int PalcoTB_Boneco(int id, Vec2 onde)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return 0;
		int boneco = Forjar("bancada: arremessado", onde, pl.Zone, "bancada_dtrilha_boneco").Id;
		_corposDaTrilha.Add(boneco);
		return boneco;
	}

	/// <summary>
	/// ARREMESSA o corpo pela porta de producao, com a forca de referencia do Core (`Empurrao.ResistenciaPadrao`) e `tiques` tiques do
	/// DM (dois tiles cada). Devolve se ele saiu voando.
	/// </summary>
	internal bool PalcoTB_Arremessar(int alvo, Vec2 rumo, int tiques)
	{
		if (!_players.TryGetValue(alvo, out ServerPlayer? d)) return false;
		Arremessar(d, rumo, Empurrao.ResistenciaPadrao, tiques);
		return d.TiquesDeVoo > 0;
	}

	/// <summary>Uma marca no chao da zona do robo, pela porta unica de decalque -- a guarda da marca que nao e de corpo arremessado.</summary>
	internal void PalcoTB_Marca(int id, Protocol.Decal tipo, Vec2 onde, Facing dir)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl)) MandarDecalque(pl.Zone, tipo, onde, dir);
	}

	/// <summary>Poe o corpo no ponto pelo funil do teleporte de producao (`CravarPosicao`) -- o robo volta ao centro do campo.</summary>
	internal void PalcoTB_Por(int id, Vec2 onde)
	{
		if (_players.TryGetValue(id, out ServerPlayer? pl)) CravarPosicao(pl, onde);
	}

	/// <summary>Tira do mundo um corpo deste palco.</summary>
	internal void PalcoTB_Tirar(int corpo)
	{
		_corposDaTrilha.Remove(corpo);
		if (_players.TryGetValue(corpo, out ServerPlayer? c)) RemoverNpc(c);
	}

	/// <summary>Tira do mundo todo corpo que este palco pos -- a limpeza do fim do robo.</summary>
	internal void PalcoTB_TirarTodos()
	{
		foreach (int corpo in _corposDaTrilha.ToList()) PalcoTB_Tirar(corpo);
	}
}
