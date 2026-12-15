namespace Jandirus.Core.Stats;

/// <summary>
/// (2026-12-08, pedido 320) O RIVAL NA FICHA -- o habitante que este personagem tornou seu rival (ver `Npc.Rivalidade`). Campo publico da
/// ficha, entao vai pro save sozinho (`CharacterSave.Ficha`, `IncludeFields`), como os `Aliados`: o rival volta no login com a razao e o
/// poder onde estavam -- e vai embora com o personagem (a vaga reciclada nasce com uma ficha nova, sem ninguem).
/// </summary>
public partial class Fighter
{
	/// <summary>O rival deste personagem. Nulo = nenhum (um por personagem) -- e save antigo nao carrega nada.</summary>
	public Jandirus.Core.Npc.RivalDeTreino? Rival;
}
