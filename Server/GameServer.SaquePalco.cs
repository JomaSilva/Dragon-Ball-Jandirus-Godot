namespace Jandirus.Server;

/// <summary>
/// A PORTA DE PALCO DA `--diaganimais` pro pedido 293 (2026-12-05, `Client/RoboDeAnimais.cs`, a familia F2): a carcaca some POR FORA
/// com a tela de revistar aberta nela -- o que o teto da zona, o dano, o prazo ou outro jogador tirando a ultima carne fariam. E a
/// porta unica de producao (`DesfazerOCadaver`: sai da zona e manda o `S2C.PeerLeft`), sem o fechamento que o `Saquear` manda a quem
/// tirou a ultima carne. Quem fecha a tela, ai, e so o cliente (`TelaDeInventario.AoSairDoMundo`).
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Desfaz a carcaca de bicho com este id pela porta de producao. Devolve se ela existia. SO PRA BANCADA.</summary>
	internal bool DesfazerCarcacaDeTeste(int id)
	{
		if (!_carcacas.TryGetValue(id, out var registro)) return false;
		DesfazerOCadaver(registro.Corpo);
		return true;
	}
}
