using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-15, o pedido 394) Primeiro pouso, login ou teleporte de jogador real. O livro do batismo
	// ja registra exatamente essas tres portas. Uma orbita avistada ou um terreno pronto nao bastam.
	private const string MoldeDeBroly = "broly_vampa";
	private static readonly string ChaveDeVampa = ChaveDePlaneta.De(Sistemas.Vampa).Texto;
	private static bool EhBroly(ServerPlayer npc) => npc.Papel?.Molde.Id == MoldeDeBroly;
	private static bool EhOBrolyDeVampa(ServerPlayer npc) => EhBroly(npc) && npc.DonoDoClone == 0;

	private void AcordarBroly()
	{
		NomeDePlaneta? livro = _batismos.De(ChaveDeVampa);
		if (livro is not { AssinaturaDoDescobridor.Length: > 0 } || livro.EstagioDeBroly < 0) return;
		if (_players.Values.Any(EhOBrolyDeVampa)) return;

		// No reinicio a descoberta precede o mapa. A mesma encomenda do pouso so devolve a zona pronta.
		PlanetaNoEspaco planeta = Sistemas.Vampa;
		ZoneKey zona = Espaco.ZonaDe(planeta);
		if (ZonaMorta(zona) || MundoDaZona(zona, planeta) is not { } mundo) return;
		Vec2 pos = mundo.Colisao.PontoLivrePerto(mundo.Chegada + new Vec2(0, -8 * ZoneCollision.TileSize));
		ServerPlayer? npc = NascerNpc(MoldeDeBroly, zona, pos, planeta.Seed);
		if (npc?.Papel is not { } papel) return;

		// A fase vem do roteiro. O BP da base e o mesmo em toda a escada, a forma usa a curva do jogador.
		papel.Estagio = Math.Clamp(livro.EstagioDeBroly ?? 0, 0, papel.Molde.Estagios.Length - 1);
		EntrarNoDegrau(npc, cura: 0, anunciar: false);
		// Ao religar, o corpo nasce na base antes de recobrar a fase. Quem ja voltou a Vampa recebe a forma sem a cena.
		if (!npc.Forma.NaBase) SincronizarFormas(npc);
	}

	// So uma mudanca no confronto de verdade grava. A lembranca da luta na mente nao move o chefe do planeta.
	private void GuardarFaseDeVampa(ServerPlayer npc, int fase)
	{
		if (!EhOBrolyDeVampa(npc) || _batismos.De(ChaveDeVampa) is not { } livro || livro.EstagioDeBroly == fase) return;
		livro.EstagioDeBroly = fase;
		SalvarBatismos();
	}
}
