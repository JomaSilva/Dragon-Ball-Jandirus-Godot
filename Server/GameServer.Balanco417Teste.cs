// (2026-12-16, o pedido 417) A aproximacao de perfis se limita aos tres intervalos intermediarios.
#if DEBUG
using Jandirus.Core.Stats;
using Jandirus.Core.Races;
namespace Jandirus.Server;

public sealed partial class GameServer
{
	private void TesteBalanco417(Action<bool, string> ok)
	{
		ok(Fighter.CorrecaoDeTreino417("Alien", "None", 0, false) == 1
			&& Fighter.CorrecaoDeTreino417("Alien", "None", 4, false) == 1, "BAL417.1 primeira e depois da quarta intactas");
		ok(Fighter.CorrecaoDeTreino417(BioAndroids.Raca, "None", 3, false) == 1.12
			&& Fighter.CorrecaoDeTreino417(BioAndroids.Raca, "None", 3, true) == 1, "BAL417.2 bio por DNA");
		ok(Fighter.CorrecaoDeTreino417("Majin", "Corrupted Majin", 3, false) == 1.06
			&& Fighter.CorrecaoDeTreino417("Saiyan", "Normal", 3, true) == 1, "BAL417.3 especial sem mudar o controle");
		var f = new Fighter { techmod = .25, techskill = 1, techXp = 0 };
		f.Estudar(50);
		ok(f.techXp == 25 && Fighter.RitmoTech417(1) == 1 && Fighter.RitmoTech417(3) == 3, "BAL417.4 estudo e especialidades");
	}
}
#endif
