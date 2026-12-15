using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Social;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// ============================ A BANCADA DA MORTE E DO OUTRO MUNDO (`--alemteste`) ============================
/// *"falta fazer o personagem quando MORRER ir pro OUTRO MUNDO e a AUREOLA aparecer sobre a
/// cabeca"* -- o pedido do dono, e esta e a bancada que faltava pra ele.
///
/// ============================ POR QUE ELA PRECISOU EXISTIR ============================
/// A viagem e a auréola foram escritas, compiladas e commitadas **sem uma linha de bancada**, e o
/// levantamento que veio depois disse a frase que originou este arquivo: *"nao existe nenhum ponto
/// de entrada headless que mate um jogador com `Peer`; nao vi um `IrProAlem` disparar em execucao"*.
/// Codigo lido e codigo que compila nao sao codigo que RODA -- e a primeira coisa que esta bancada
/// achou foi um defeito que apagava o pedido inteiro:
///
///     **o `IrProAlem` nunca rearmava o `RelogioDaMorte`.** O campo continuava com o vencimento dos
///     2 s, ja passado; no tique seguinte (33 ms) a triagem chamava o `PassoDaMorte` de novo, o
///     corpo ja estava no alem, e o `Renascer` disparava. O jogador via o Outro Mundo por UM QUADRO,
///     enquanto o log anunciava "60s ate voltar a vida". `Alem.MsNoAlem` estava escrita, documentada
///     em vinte linhas, e o unico consumidor dela era essa mensagem.
///
/// Nada em jogo reclamaria: quem morre volta a vida no berco de qualquer jeito, que e o que o port
/// fazia antes da viagem. O sintoma era a AUSENCIA de um lugar.
/// ==================================================================
///
/// ============================ AS SETE FAMILIAS ============================
///   1. **O LUGAR** -- as tres zonas do alem existem no catalogo, `EhOAlem` responde as tres e nao
///      responde a Terra, e a mesa do Enma cai onde o `Death.dm:110` manda (com a inversao do Y do
///      BYOND conferida na conta, e o ponto conferido contra a COLISAO do mapa convertido).
///   2. **O FUNIL** -- `Morrer()` sozinho arma o relogio, porque o gancho `AoMorrer` esta instalado
///      pelo `PrepararCombate`. Reprova se alguem voltar a escrever o prazo a mao num chamador.
///   3. **A TRIAGEM** -- os corpos que NAO vao. Um por grupo do `Core/Npc/Gente.cs`, e cada um pelo
///      caminho de producao (`VenceuOPrazoDaMorte`), nao por um crivo copiado aqui.
///   4. **A VIAGEM** -- o host morre de verdade: cai **sem auréola** (ele e o cadaver, e o cadaver do
///      DM e fotografado antes de ela existir -- `Death.dm:64-67` x `:106-108`), espera, sobe, chega
///      inteiro, de pe, curado, COM auréola e AINDA MORTO. E o relogio da segunda etapa e conferido
///      -- a familia que nasceu do defeito acima.
///   5. **A AUREOLA NO FIO** -- ela e detectada por DIFERENCA e nao por chamada: uma morte escrita
///      DIRETO na ficha (como fazem o restauro da mente, o G4 e a gestacao) tem que acender do mesmo
///      jeito. E o pacote nao sai quando nada muda.
///   6. **O QUE SE PODE FAZER MORTO** -- o `move = 1` do `Death()` e as negativas do original que ficaram: sem Zenkai e
///      Ki drenando em dobro. O "sem digerir" do DM nao veio: desde o pedido 220 o morto queima o vigor e a digestao o devolve,
///      e (6b, 2026-12-07, o pedido 314) o tanque dele nao cai e ele nao precisa de comida -- *"la n tem comida"*.
///   7. **NAO SAIR DO ALEM** -- as passagens do alem so levam ao alem, decolar de la e recusado, e a
///      recusa nova (`OAlemNaoDeixaSair`) responde ao caso que os mapas de hoje nao produzem.
///   8. **A VOLTA** -- o `ReviveMe()` do DM tem que desfazer **tudo** o que a morte fez. Item a item,
///      contra a lista do `Renascer` -- e a auréola some junto, sem uma segunda linha.
/// ==========================================================
///
///     Godot --headless --path . --host --rede 7976 --alemteste --raca Saiyan
///                      --conta bancada_alem --nome Falecido
///
/// ============================ O QUE ELA MEXE, E COMO DEVOLVE ============================
/// Ela **mata o host de verdade** -- e o unico jeito de exercitar o `EhJogador`, porque um corpo
/// forjado nao tem `Peer` e a triagem o recusa por desenho (que e o item 3). Tudo o que ela toca do
/// host e fotografado antes e devolvido no `finally`: zona, posicao, `dead`, corpo, Ki, o relogio da
/// morte e a auréola enviada. Os corpos forjados saem do `_players` e das listas de zona.
///
/// **A AUREOLA DO CLIENTE NAO E MEDIDA AQUI** e nem poderia: pacote que saiu no fio nao volta. A
/// camada de desenho tem bancada propria, do outro lado -- `RoboDeForma.AAureolaSobreACabeca`.
/// ==================================================================================
/// </summary>
public partial class GameServer
{
	private bool _alemDeTeste;

	/// <summary>Faixa de ids propria -- longe do `_nextId` e das faixas das outras bancadas.</summary>
	private const int IdBaseDoAlemDeTeste = 91_300;

	private int _alemOk, _alemFalhou;

	private void AfirmarAlem(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _alemOk++; GD.Print($"[alem]   OK    {oque}"); return; }
		_alemFalhou++;
		GD.PrintErr($"[alem]   FALHA {oque}   {detalhe}");
	}

	private void RodarBancadaDoAlem(ServerPlayer pl)
	{
		_alemOk = _alemFalhou = 0;
		GD.Print("[alem] ================ A MORTE, O OUTRO MUNDO E A AUREOLA ================");

		// A FOTO DO HOST. Ele vai MORRER aqui dentro -- ver o cabecalho.
		ZoneKey zonaGuardada = pl.Zone;
		Vec2 posGuardada = pl.Pos;
		bool mortoGuardado = pl.Ficha.dead, koGuardado = pl.Ficha.KO;
		long relogioGuardado = pl.RelogioDaMorte;
		bool viajouGuardado = pl.MorteJaViajou;
		bool aureolaGuardada = pl.EnvAureola;
		double kiGuardado = pl.Ficha.Ki, vigorGuardado = pl.Ficha.stamina;
		double zeniGuardado = pl.Ficha.Zeni;
		long debuffGuardado = pl.Ficha.zeni_revive_debuff_until;
		bool treinoGuardado = pl.Ficha.train, medGuardada = pl.Ficha.med;
		double nutricaoGuardada = pl.Ficha.CurrentNutrition;
		bool voandoGuardado = pl.Voando;

		var forjados = new List<ServerPlayer>();
		List<string>? escutaAntes = EscutaDeAvisos;
		EscutaDeAvisos = [];

		try
		{
			AfirmarAlem("PRECONDICAO: o host tem dono na tela (sem `Peer` a triagem o recusaria)",
						EhJogador(pl));

			OLugarEACoordenada();
			OFunilArmaORelogio(pl);
			ATriagemDosCorpos(pl, forjados);
			AViagemAoOutroMundo(pl);
			AAureolaSaiPorDiferenca(pl);
			OQueSePodeFazerMorto(pl);
			OMortoNaoPerdeFome(pl);   // (2026-12-07, o pedido 314)
			DoAlemNaoSeSaiAndando(pl);
			OEnmaEAVoltaPaga(pl);
			OFantasmaRegeneraLutaEMorreDeNovo(pl);
			OFantasmaGravadoCaidoLevantaNoLogin(forjados, zonaGuardada, posGuardada);
			AAlmaForaDoOutroMundoVolta(pl, forjados, zonaGuardada, posGuardada);
			AFormaQueTiraAsRedeasNoFantasma(pl, forjados, zonaGuardada);   // (2026-12-08, pedido 318)
			AsParedesDoOutroMundoNaoCaem();
			AsPortasDoOutroMundoEAAlma(pl);
			OMuroDoOutroMundoBarraQuemVoa();
			OCorpoQueFicaEOPrecoDoRevive(pl, forjados, zonaGuardada, posGuardada);

			AfirmarAlem("a bancada chegou ao fim (sem esta linha, abortar no meio reportaria '0 falhas')",
						true);
		}
		catch (Exception e)
		{
			AfirmarAlem($"a bancada rodou inteira (estourou: {e.Message})", false, e.StackTrace ?? "");
		}
		finally
		{
			EscutaDeAvisos = escutaAntes;
			MortoNaoRegeneraDeTeste = false;
			MortoNaoTransformaDeTeste = false;

			foreach (ServerPlayer f in forjados)
			{
				_npcsPraTirar.Remove(f);
				_players.Remove(f.Id);
				ZoneList(f.Zone.Hash).Remove(f);
				f.Peer = null;   // o `Peer` emprestado nao pode sair daqui em corpo nenhum
			}

			// O HOST VOLTA VIVO E NO LUGAR. `Reviver` antes de mover: um corpo morto largado na
			// zona de origem seria a bancada deixando o jogo pior do que encontrou.
			pl.Combate.Reviver();
			pl.Ficha.dead = mortoGuardado;
			pl.Ficha.KO = koGuardado;
			pl.Ficha.Ki = kiGuardado;
			pl.Ficha.stamina = vigorGuardado;
			pl.Ficha.Zeni = zeniGuardado;
			pl.Ficha.zeni_revive_debuff_until = debuffGuardado;
			pl.Ficha.train = treinoGuardado;
			pl.Ficha.med = medGuardada;
			pl.Ficha.CurrentNutrition = nutricaoGuardada;
			pl.RelogioDaMorte = relogioGuardado;
			pl.MorteJaViajou = viajouGuardado;
			pl.EnvAureola = aureolaGuardada;
			pl.Voando = voandoGuardado;
			if (!pl.Zone.Equals(zonaGuardada)) MoveToZone(pl.Id, zonaGuardada, posGuardada);
			else pl.Pos = posGuardada;
			pl.Combate.SincronizarVida();
			MandarAureola(pl);
		}

		GD.Print($"[alem] ================ {_alemOk} passaram, {_alemFalhou} falharam ================");
	}

	// =====================================================================
	// 1) O LUGAR E A COORDENADA
	// =====================================================================
	/// <summary>
	/// AS TRES ZONAS E A MESA DO ENMA. A conta do Y e o unico lugar deste caminho que erra CALADO: uma
	/// inversao errada nao quebra nada, so cospe o morto no lugar errado do Outro Mundo -- e ninguem
	/// tem como saber qual era o lugar certo sem abrir o `.dmm`.
	/// </summary>
	private void OLugarEACoordenada()
	{
		GD.Print("[alem] -- 1) o lugar e a coordenada --");

		foreach (string nome in new[] { Alem.ZonaDoOutroMundo, Alem.ZonaDoCeu, Alem.ZonaDoInferno })
		{
			AfirmarAlem($"a zona '{nome}' existe no catalogo (mapa convertido do .dmm)",
						_catalogo?.Get(nome) != null);
			AfirmarAlem($"...e o `EhOAlem` a reconhece", Alem.EhOAlem(nome));
		}

		// A OUTRA METADE DA PERGUNTA. Sem ela, um `EhOAlem` que devolvesse `true` pra tudo passaria em
		// todas as linhas acima -- e o morto ficaria de pe em qualquer planeta.
		AfirmarAlem("e a Terra NAO e o alem (o crivo nao e um `return true`)",
					!Alem.EhOAlem("Earth") && !Alem.EhOAlem(SpawnZone));

		// ============================ A INVERSAO DO Y, CONFERIDA NA CONTA ============================
		// `loc = locate(187, 104, 6)` -- `Death.dm:110`. No BYOND o eixo cresce pra CIMA; aqui, pra
		// baixo. Com uma altura de 500 tiles a linha 104 do original vira a 396 daqui, e a bancada
		// escreve os dois numeros pra a divergencia saltar aos olhos.
		// ==========================================================================================
		const int alturaFicticia = 500;
		Vec2 mesa = Alem.MesaDoEnma(alturaFicticia);
		int cx = (int)(mesa.X / ZoneCollision.TileSize);
		int cy = (int)(mesa.Y / ZoneCollision.TileSize);
		AfirmarAlem("a coluna sai direto do DM (x 187 -> celula 186, base 0)", cx == Alem.EnmaX - 1, $"{cx}");
		AfirmarAlem("e a LINHA e invertida (y 104 do BYOND, altura 500 -> celula 396)",
					cy == alturaFicticia - Alem.EnmaY, $"{cy}");
		AfirmarAlem("...e o ponto cai no MEIO do tile, e nao na quina",
					Mathf.IsEqualApprox(mesa.X % ZoneCollision.TileSize, ZoneCollision.TileSize / 2f));

		// ============================ E ELE E LIVRE NO MAPA DE VERDADE ============================
		// A altura ficticia acima prova a FORMULA; esta metade prova o LUGAR. Cair dentro de uma
		// parede no Outro Mundo seria a segunda maneira de prender alguem -- a primeira era nao ter
		// como voltar.
		// ====================================================================================
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(alem);
		AfirmarAlem("o mapa do Outro Mundo carrega (sem ele a chegada seria um palpite)", mapa != null);
		if (mapa == null) return;

		Vec2 real = MesaDoEnma(alem);
		AfirmarAlem("a chegada e uma celula LIVRE do z6 convertido (nao e parede)",
					!mapa.BlockedCell((int)(real.X / ZoneCollision.TileSize),
									  (int)(real.Y / ZoneCollision.TileSize)),
					$"({(int)(real.X / ZoneCollision.TileSize)},{(int)(real.Y / ZoneCollision.TileSize)})");
	}

	// =====================================================================
	// 2) O FUNIL -- um lugar so decide "morreu"
	// =====================================================================
	/// <summary>
	/// `Morrer()` SOZINHO TEM QUE ARMAR O RELOGIO. E a prova de que o gancho `CombatState.AoMorrer`
	/// esta instalado -- e de que ninguem precisa (nem deve) escrever o prazo a mao.
	///
	/// COMO REPROVA: tire a linha do `AoMorrer` do `PrepararCombate` e todo caminho de morte do jogo
	/// (soco, Kamehameha, explosao de planeta, calor da estrela, fome, verb de admin) para de contar
	/// o tempo -- o corpo fica morto no chao pra sempre, e nenhum deles tem uma linha de codigo em
	/// comum onde isso apareceria.
	/// </summary>
	private void OFunilArmaORelogio(ServerPlayer pl)
	{
		GD.Print("[alem] -- 2) o funil da morte --");

		pl.RelogioDaMorte = 0;
		pl.Ficha.train = true;   // morre com a tecla T ligada -- ver a prova do treino logo abaixo
		pl.Ficha.med = true;
		long antes = NowMs();
		bool morreu = pl.Combate.Morrer(ignorarSeguro: true);

		AfirmarAlem("`Morrer()` responde que a morte aconteceu", morreu);
		AfirmarAlem("...e morrer DESLIGA o treino e a meditacao (`KO.dm:57-58`, o `KO(-1)` do `Death()`): "
					+ "sem isto quem morria treinando seguia ganhando BP no Outro Mundo",
					!pl.Ficha.train && !pl.Ficha.med);
		AfirmarAlem("...e ela SOZINHA arma o relogio (o gancho `AoMorrer` esta instalado)",
					pl.RelogioDaMorte >= antes + Alem.MsNoChao, $"{pl.RelogioDaMorte - antes} ms");
		AfirmarAlem("...com o prazo do CADAVER, os 2 s ate subir (e nao 'nunca', que e o do alem)",
					pl.RelogioDaMorte - antes < Alem.MsNoChao + 1000, $"{pl.RelogioDaMorte - antes} ms");

		// E MORRER DE NOVO NAO REARMA. `Morrer()` sai na primeira linha quando `dead` ja e verdadeiro
		// -- sem isso, um segundo golpe num cadaver empurraria a viagem pra frente pra sempre.
		long armado = pl.RelogioDaMorte;
		AfirmarAlem("morrer DE NOVO nao acontece (e nao empurra o prazo pra frente)",
					!pl.Combate.Morrer(ignorarSeguro: true) && pl.RelogioDaMorte == armado);
	}

	// =====================================================================
	// 3) A TRIAGEM -- os corpos que NAO vao
	// =====================================================================
	/// <summary>
	/// ============================ TRES GRUPOS, TRES DESTINOS, PELO CAMINHO DE PRODUCAO ============================
	/// A pergunta e a do <see cref="Gente"/>, e esta familia chama o <see cref="VenceuOPrazoDaMorte"/>
	/// de verdade -- **nao um crivo copiado pra ca**. Copiar seria medir a copia: no dia em que a
	/// triagem mudasse, a bancada continuaria verde falando da regra de ontem.
	///
	/// O QUE ESTA EM JOGO, se ela reprovar: um reflexo da mente apareceria **de pe na mesa do Enma**,
	/// e um cidadao de Namek renasceria na Terra 15 s depois de morrer, pra sempre.
	/// ========================================================================================================
	/// </summary>
	private void ATriagemDosCorpos(ServerPlayer pl, List<ServerPlayer> forjados)
	{
		GD.Print("[alem] -- 3) os corpos que nao vao --");

		if (_moldes?.Get("cidadao") is not { } molde)
		{
			AfirmarAlem("o molde 'cidadao' carregou do npcs.json (sem ele nao ha NPC a triar)", false);
			return;
		}

		ServerPlayer Forjar(int i, string nome)
		{
			var novo = new ServerPlayer
			{
				Id = IdBaseDoAlemDeTeste + i,
				Peer = null,
				Name = nome,
				Race = "Human",
				Genero = "Male",
				Idade = 25,
				Zone = pl.Zone,
				Pos = pl.Pos,
				Conta = $"bancada_alem_{i}",
				Slot = 0,
				Ficha = new Fighter { Race = "Human", BP = 1000 },
				Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			novo.Ficha.Class = "Normal";
			PorNoMundo(novo);
			forjados.Add(novo);
			return novo;
		}

		// --- o NPC DO MUNDO: sai do mundo, nao viaja e nao renasce ---
		ServerPlayer npc = Forjar(1, "bancada: cidadao");
		npc.Papel = new PapelDeNpc(molde, 1);
		npc.Combate.Morrer(ignorarSeguro: true);
		VenceuOPrazoDaMorte(npc);
		AfirmarAlem("o NPC DO MUNDO e enfileirado pra SAIR do mundo", _npcsPraTirar.Contains(npc));
		AfirmarAlem("...e nao foi pro Outro Mundo (nem renasceu)",
					!Alem.EhOAlem(npc.Zone) && npc.Ficha.dead, npc.Zone.Name);
		_npcsPraTirar.Remove(npc);

		// --- o TERCEIRO GRUPO: clone/reflexo/boneco/corpo forjado ---
		ServerPlayer reflexo = Forjar(2, "bancada: reflexo da mente");
		reflexo.Combate.Morrer(ignorarSeguro: true);
		VenceuOPrazoDaMorte(reflexo);
		AfirmarAlem("o REFLEXO (sem dono e sem papel) nao vai pro alem",
					!Alem.EhOAlem(reflexo.Zone), reflexo.Zone.Name);
		AfirmarAlem("...nem renasce vivo na Terra (era o `else` largo do tique antigo)",
					reflexo.Ficha.dead);
		AfirmarAlem("...nem sai do mundo como NPC (quem o ergueu e que cuida dele)",
					!_npcsPraTirar.Contains(reflexo));
		AfirmarAlem("...e o relogio dele nao volta a vencer (o funil nao o reexamina todo tique)",
					reflexo.RelogioDaMorte == long.MaxValue, $"{reflexo.RelogioDaMorte}");

		// ============================ O BONECO DO CORPO LARGADO -- E ELE TEM `Peer` ============================
		// O unico corpo que passa pelas DUAS primeiras pernas do crivo: ele carrega o `Peer` e a Ficha
		// do dono de proposito (pro Sense enxergar quem esta em transe). So a terceira o recusa.
		//
		// EMPRESTAR O `Peer` AQUI E SEGURO porque o destino deste grupo e escrever um numero e mais
		// nada -- nenhum pacote sai. Emprestar num corpo que VIAJASSE mandaria um `ZoneChanged` com o
		// id errado pro cliente do host, e a tela dele trocaria de planeta sozinha.
		// ================================================================================================
		ServerPlayer boneco = Forjar(3, "bancada: boneco largado");
		boneco.DonoDoCorpoLargado = pl.Id;
		boneco.Peer = pl.Peer;
		boneco.Combate.Morrer(ignorarSeguro: true);
		VenceuOPrazoDaMorte(boneco);
		boneco.Peer = null;
		AfirmarAlem("o BONECO DO CORPO LARGADO nao vai pro alem, mesmo com `Peer` na mao",
					!Alem.EhOAlem(boneco.Zone) && boneco.RelogioDaMorte == long.MaxValue,
					$"{boneco.Zone.Name} / {boneco.RelogioDaMorte}");
		AfirmarAlem("...e a razao e a 3a perna do crivo, e nao o `Peer`",
					!Gente.EhJogador(true, null, boneco.DonoDoCorpoLargado));
	}

	// =====================================================================
	// 4) A VIAGEM
	// =====================================================================
	/// <summary>
	/// ============================ O HOST MORRE DE VERDADE E SOBE ============================
	/// A familia central: o percurso inteiro do `Death.dm`, com o corpo de alguem que tem dono na
	/// tela. Ela entra com um BRACO DECEPADO de proposito -- `RegrowLimb` roda ANTES do `loc =`
	/// (`:86-89`), e sem ele a primeira coisa que o jogador veria do alem seria um defeito.
	/// ====================================================================================
	/// </summary>
	private void AViagemAoOutroMundo(ServerPlayer pl)
	{
		GD.Print("[alem] -- 4) a viagem --");

		// (ele ja esta morto: a familia 2 o matou, e o cadaver dela e o ponto de partida desta)
		if (pl.Combate.Corpo.Achar("Braco direito") is { } braco) { braco.Decepado = true; braco.Vida = 0; }
		pl.Combate.SincronizarVida();

		AfirmarAlem("CAIDO no mundo dos vivos: o morto ainda nao esta de pe",
					!pl.MortoDePe && pl.Deitado, $"dePe={pl.MortoDePe} deitado={pl.Deitado}");
		AfirmarAlem("...e a pose que os outros veem e a de nocaute (o cadaver que o port nao tem)",
					pl.Pose(NowMs(), CanalDeKiDe(pl.Id).canal) == Protocol.Pose.Nocauteado);

		// ============================ O CADAVER NAO TEM AUREOLA -- O BUG QUE O DONO FOTOGRAFOU ============================
		// *"o personagem fica com AUREOLA NO CORPO MORTO dele, oq n deveria acontecer. o corpo q fica
		// no MAPA DOS VIVOS deveria ser o EXATO CORPO DELE QUANDO MORRE, sem a aureola"*.
		//
		// A bancada media isto ao contrario: ela AFIRMAVA a aureola no cadaver, porque o crivo antigo
		// era `TemAureola(morto) => morto` e a bancada foi escrita pra descrever o crivo em vez de
		// descrever o DM. Aqui esta a ordem do original, medida: `GenerateCorpse()` no passo 5
		// (`Death.dm:64-67`) copia os overlays de ENTAO; o `overlayList += 'Halo.dmi'` so vem no passo
		// 10 (`:106-108`), na linha de cima do `loc =` (`:110`).
		// ============================================================================================================
		AfirmarAlem("O CADAVER NAO TEM AUREOLA -- ele e o corpo exato de quem caiu (`Death.dm:64-67`)",
					!Alem.TemAureola(pl.Ficha.dead, pl.MorteJaViajou),
					$"morto={pl.Ficha.dead} viajou={pl.MorteJaViajou}");
		pl.EnvAureola = true;               // finge que o fio ja anunciou uma: o tique tem que APAGAR
		TickDasAureolas();
		AfirmarAlem("...e o tique APAGA a auréola de um cadaver que a tivesse (o corpo do dono, na foto)",
					!pl.EnvAureola);

		// E O CRIVO NAO E "sem aureola nunca": a metade que da sentido a de cima. Sem ela, um
		// `TemAureola => false` passaria em todas as linhas desta familia.
		AfirmarAlem("...mas o crivo NAO e um `return false`: o mesmo morto, ja viajado, tem auréola",
					Alem.TemAureola(true, true) && !Alem.TemAureola(false, true));

		AfirmarAlem("CAIDO no mundo dos vivos o passo e RECUSADO pelo funil de vetor (`PodeMexerOCorpo`)",
					!PodeMexerOCorpo(pl));
		double hpAntesDaViagem = pl.Ficha.HP;

		ZoneKey antes = pl.Zone;
		long marcado = NowMs();
		PassoDaMorte(pl);   // vence o prazo dos 2 s

		AfirmarAlem("A MORTE LEVA PRO OUTRO MUNDO -- o pedido do dono",
					pl.Zone.Name == Alem.ZonaDoOutroMundo, $"{antes.Name} -> {pl.Zone.Name}");
		AfirmarAlem("...na MESA DO ENMA (`loc = locate(187,104,6)`)",
					Vec2.Distance(pl.Pos, MesaDoEnma(ZoneKey.Premade(Alem.ZonaDoOutroMundo))) < 1f,
					$"{pl.Pos}");
		AfirmarAlem("...e ele continua MORTO (a viagem nao e um revive)", pl.Ficha.dead);
		AfirmarAlem("...DE PE, como o `Un_KO()` do DM (`Death.dm:89`)",
					pl.MortoDePe && !pl.Deitado);
		AfirmarAlem("...INTEIRO: o braco decepado VOLTOU e a vida esta em 100 (`RegrowLimb` + `SpreadHeal(100,1,1)`, "
					+ "`Death.dm:86-88,111` -- o dono: 'ao morrer voce acorda no outro mundo 100% curado de tudo')",
					pl.Combate.Corpo.Achar("Braco direito") is { Decepado: false } && pl.Ficha.HP >= 99.99,
					$"braco decepado={pl.Combate.Corpo.Achar("Braco direito")?.Decepado} hp {hpAntesDaViagem:0.##} -> {pl.Ficha.HP:0.##}");
		AfirmarAlem("...e DE PE no Outro Mundo o passo e ACEITO: o morto ANDA (`Death.dm:104` `move = 1`)",
					PodeMexerOCorpo(pl));
		AfirmarAlem("...e o voo caiu na travessia (ninguem chega ao alem pairando)",
					!pl.Voando && Mathf.IsZeroApprox(pl.Altitude));

		// ============================ E A AUREOLA ACENDE **NA VIAGEM** -- `Death.dm:106-108` ============================
		// O passo 10 do original, na linha de cima do `loc =`. Repare que **nao houve tique nenhum**
		// entre o `PassoDaMorte` e esta linha: o `EnvAureola` ja saiu verdadeiro porque o bit e escrito
		// ANTES do `MoveToZone`, e quem apresenta a auréola a zona de destino e o `TrocarAureolas` de
		// dentro dele. Se alguem mover a escrita pra depois do `MoveToZone`, esta linha reprova -- e o
		// sintoma em jogo seria a auréola piscando ausente na chegada ate o tique de 5 Hz alcancar.
		// ========================================================================================================
		AfirmarAlem("A AUREOLA ACENDE NA VIAGEM, e nao na morte (`overlayList += 'Halo.dmi'`, `:106-108`)",
					pl.MorteJaViajou && Alem.TemAureola(pl.Ficha.dead, pl.MorteJaViajou));
		AfirmarAlem("...e ela ja foi apresentada a zona de destino SEM esperar o tique (`TrocarAureolas`)",
					pl.EnvAureola);

		// ============================ O RELOGIO DA SEGUNDA ETAPA -- A FAMILIA QUE ACHOU O DEFEITO ============================
		// Sem esta linha o campo ficava com o vencimento dos 2 s, JA PASSADO: o tique seguinte
		// chamava o `PassoDaMorte` de novo, o corpo ja estava no alem, e o `Renascer` disparava 33 ms
		// depois de chegar. O Outro Mundo durava um quadro -- e o log dizia "60s ate voltar a vida".
		// ========================================================================================================
		AfirmarAlem("NAO HA PRAZO NO ALEM: o relogio da morte esta TRANCADO (nao ha volta automatica)",
					pl.RelogioDaMorte == long.MaxValue, $"{pl.RelogioDaMorte}");
		AfirmarAlem("...e o funil NAO o tira de la antes da hora",
					NowMs() < pl.RelogioDaMorte);

		// A PROVA DO PRAZO E ELE NAO VENCER: chamar a triagem agora nao pode mover ninguem.
		ZoneKey ondeEstava = pl.Zone;
		if (pl.Ficha.dead && NowMs() >= pl.RelogioDaMorte) VenceuOPrazoDaMorte(pl);
		AfirmarAlem("...conferido pelo caminho do tique: ele continua no Outro Mundo",
					pl.Zone.Hash == ondeEstava.Hash && pl.Ficha.dead, pl.Zone.Name);
	}

	// =====================================================================
	// 5) A AUREOLA NO FIO
	// =====================================================================
	/// <summary>
	/// ============================ POR DIFERENCA, E NAO POR CHAMADA ============================
	/// A tentacao era mandar o pacote de dentro do `AMorteAconteceu` e do `Renascer`. Seriam dois
	/// lugares -- e `Ficha.dead` e escrito DIRETO em pelo menos quatro outros que nao passam por
	/// nenhum dos dois (o restauro da mente, a volta no tempo do G4, o reflexo que nasce vivo, a
	/// gestacao do bio-androide). Esta familia encena justamente esse quinto caminho: escreve `dead`
	/// na unha e cobra o tique.
	/// ======================================================================================
	/// </summary>
	private void AAureolaSaiPorDiferenca(ServerPlayer pl)
	{
		GD.Print("[alem] -- 5) a auréola --");

		// ============================ A AUREOLA E `dead && ja viajou`, E A CONJUNCAO E O DESENHO ============================
		// Ela **nao e mais** `Ficha.dead` sozinho (era, e era o bug do dono -- ver a familia 4). Mas
		// continua sendo uma CONJUNCAO com `dead`, e e dai que vem a propriedade que este port nao quis
		// perder: apagar a morte apaga a auréola sem que caminho nenhum de revive saiba que ela existe.
		// As quatro linhas abaixo sao a tabela verdade inteira do crivo.
		// ============================================================================================================
		AfirmarAlem("morto e ja viajado: TEM auréola", Alem.TemAureola(true, true));
		AfirmarAlem("morto e AINDA CADAVER: nao tem -- o corpo no mapa dos vivos e o exato de quem caiu",
					!Alem.TemAureola(true, false));
		AfirmarAlem("vivo: nao tem, tenha viajado ou nao (a conjuncao e com `dead`, e por isso o "
				  + "revive apaga a auréola sem uma linha propria)",
					!Alem.TemAureola(false, true) && !Alem.TemAureola(false, false));

		pl.EnvAureola = false;
		TickDasAureolas();
		AfirmarAlem("o tique acende a auréola do morto", pl.EnvAureola);

		// E NAO REMANDA. O canal e o do estado LENTO (reliable, so quando muda): um pacote por tique
		// pra carregar um bit que muda duas vezes por vida seria o custo que o snapshot recusou.
		pl.EnvAureola = true;
		TickDasAureolas();
		AfirmarAlem("...e nao remanda nada quando nada mudou", pl.EnvAureola);

		// ============================ O QUINTO CAMINHO: `dead` ESCRITO NA UNHA ============================
		// Nenhum dos caminhos abaixo passa por `Morrer()` nem por `Renascer()`. Se a auréola fosse
		// mandada por chamada, todos eles deixariam o desenho errado -- e o mais visivel deles e o
		// restauro da mente, que acontece toda vez que alguem sai de um transe.
		// ============================================================================================
		pl.Ficha.dead = false;
		TickDasAureolas();
		AfirmarAlem("um revive escrito DIRETO na ficha apaga a auréola (o restauro da mente, o G4)",
					!pl.EnvAureola);

		pl.Ficha.dead = true;
		TickDasAureolas();
		AfirmarAlem("...e uma morte escrita direto a acende (a gestacao do bio-androide)",
					pl.EnvAureola);

		// ============================ E O TIQUE VE A ETAPA, NAO SO A MORTE ============================
		// O mesmo corpo, morto do mesmo jeito, com a viagem desfeita na mao: a auréola tem que APAGAR.
		// E a metade que separa este crivo do antigo -- com `TemAureola(morto) => morto` esta linha era
		// impossivel de escrever, e o cadaver do dono ficava aceso.
		// ==========================================================================================
		pl.MorteJaViajou = false;
		TickDasAureolas();
		AfirmarAlem("...mas um morto que AINDA NAO VIAJOU nao acende (a janela do cadaver)",
					!pl.EnvAureola);
		pl.MorteJaViajou = true;   // devolve a etapa: as linhas abaixo medem o corpo que ja subiu
		TickDasAureolas();

		// QUEM CHEGA NUMA ZONA VE AS AUREOLAS DE LA. Mesma familia de defeito das construcoes, das
		// portas, das feridas e das formas: o pacote existe, sai UMA vez, e quem nao estava presente
		// naquele instante nunca soube.
		pl.EnvAureola = false;
		TrocarAureolas(pl);
		AfirmarAlem("e quem CHEGA na zona e apresentado as auréolas de la", pl.EnvAureola);
	}

	// =====================================================================
	// 6) O QUE SE PODE FAZER MORTO
	// =====================================================================
	/// <summary>
	/// ============================ O MORTO ANDA, VOA, TREINA E LUTA ============================
	/// `move = 1` e escrito QUATRO vezes dentro do proprio `Death()` (`:93,104,114,127`), e o autor
	/// comenta o unico corte de combate: *"so impede Zenkai de luta no Outro Mundo (ja morto, ex:
	/// torneio do ceu)"* (`combatgains.dm:28-33`). O alem nao e uma tela de espera -- e um LUGAR, e
	/// e por isso que o Sr. Kaioh ensina la dentro.
	///
	/// AS TRES NEGATIVAS que o original escreve, e que sao o que faz o lugar custar alguma coisa.
	/// ==================================================================================
	/// </summary>
	private void OQueSePodeFazerMorto(ServerPlayer pl)
	{
		GD.Print("[alem] -- 6) o que se pode fazer morto --");

		AfirmarAlem("no alem o morto esta DE PE -- ele anda (o `move = 1` do `Death()`)",
					Alem.MortoDePe(true, Alem.ZonaDoOutroMundo)
					&& Alem.MortoDePe(true, Alem.ZonaDoCeu)
					&& Alem.MortoDePe(true, Alem.ZonaDoInferno));
		AfirmarAlem("...e FORA dele nao (o cadaver dos 2 s fica no chao)",
					!Alem.MortoDePe(true, "Earth") && !Alem.MortoDePe(false, Alem.ZonaDoOutroMundo));

		// --- SEM ZENKAI PRA QUEM JA ESTA MORTO: `if(dead) return` (`combatgains.dm:33`). (2026-10-26) O banco do Zenkai so solta no vivo e
		// na hora da morte, em dobro -- o nocaute de uma alma, nao ---
		var cobaia = new Fighter { Race = "Saiyan", BP = 1000, dead = true, zenkaiGuardado = 500 };
		cobaia.Statify();
		AfirmarAlem("MORTO nao ganha Zenkai (o torneio do ceu nao vira fazenda de BP): o nocaute de uma alma nao solta o banco",
					cobaia.SoltarOZenkai(morreuAgora: false, maioriaCritica: false, 0) == 0 && cobaia.zenkaiGuardado == 500);
		AfirmarAlem("...mas a MORTE em si solta, em dobro (senao a linha acima estaria medindo outra coisa)",
					cobaia.SoltarOZenkai(morreuAgora: true, maioriaCritica: false, 0) > 0 && cobaia.zenkaiGuardado < 500);

		// --- (2026-11-01, o pedido 220) O MORTO DIGERE E QUEIMA O VIGOR COMO O VIVO -- *"faça com q pessoas mortas nao tenham mais stamina
		// infinita"*. De 2026-10-15 ate aqui o vigor dele travava no cheio sem digerir (e o DM o cravava em 50%, `StaminaDrain.dm:35-36`). ---
		var estomago = new Fighter { Race = "Human", BP = 1000, dead = true };
		estomago.Statify();
		estomago.CurrentNutrition = Jandirus.Core.Stats.Nutricao.Tanque(estomago.Metabolism);
		estomago.stamina = estomago.maxstamina * 0.5;
		(double vigor, double ki) = Jandirus.Core.Stats.Nutricao.Digerir(estomago);
		AfirmarAlem("(220) o MORTO DIGERE: a comida vira vigor, como no vivo", vigor > 0, $"vigor +{vigor:0.####}, ki +{ki:0.####}");

		estomago.stamina = estomago.maxstamina * 0.5;
		Jandirus.Core.Stats.Nutricao.QueimarVigor(estomago);
		double depoisDeQueimar = estomago.stamina;
		Jandirus.Core.Stats.Nutricao.ManterOsInfinitos(estomago);
		AfirmarAlem("(220) ...e QUEIMA o vigor, que NAO trava mais no cheio (o cadeado do tique do corpo): o morto nao tem mais vigor infinito",
					depoisDeQueimar < estomago.maxstamina * 0.5 && Math.Abs(estomago.stamina - depoisDeQueimar) < 1e-9,
					$"{estomago.stamina:0.####}/{estomago.maxstamina:0.##}");
		Jandirus.Core.Stats.Nutricao.MortoComVigorInfinitoDeTeste = true;
		double vigorComDefeito;
		try
		{
			estomago.stamina = estomago.maxstamina * 0.5;
			(vigorComDefeito, _) = Jandirus.Core.Stats.Nutricao.Digerir(estomago);
			Jandirus.Core.Stats.Nutricao.QueimarVigor(estomago);
			Jandirus.Core.Stats.Nutricao.ManterOsInfinitos(estomago);
		}
		finally { Jandirus.Core.Stats.Nutricao.MortoComVigorInfinitoDeTeste = false; }
		AfirmarAlem("(defeito injetado: o jogo de antes do pedido 220) o morto volta a NAO digerir e a ter o vigor travado no CHEIO -- as reguas de cima sabem reprovar",
					Mathf.IsZeroApprox((float)vigorComDefeito) && Math.Abs(estomago.stamina - estomago.maxstamina) < 1e-6,
					$"vigor da comida {vigorComDefeito:0.####}; {estomago.stamina:0.##}/{estomago.maxstamina:0.##}");

		// --- O KI DRENA EM DOBRO (`CargaDeKi`, o ramo de dentro do teto) ---
		// Dois corpos identicos, um vivo e um morto, com o MESMO dt: a diferenca so pode ser o `dead`.
		Fighter vivoKi = FichaDeDrenoDeKi(false), mortoKi = FichaDeDrenoDeKi(true);
		double kiAntes = vivoKi.Ki;
		// (2026-10-13) COM `reunindo`: o que se mede aqui e o vazamento do DM, e nao o escorrer novo do excesso (igual
		// pros dois, e medido na `--v021teste`, V5) -- so o do DM dobra no morto.
		Jandirus.Core.Combat.CargaDeKi.PrecoDoExcesso(vivoKi, 1.0, reunindo: true);
		Jandirus.Core.Combat.CargaDeKi.PrecoDoExcesso(mortoKi, 1.0, reunindo: true);
		double drenoVivo = kiAntes - vivoKi.Ki, drenoMorto = kiAntes - mortoKi.Ki;
		AfirmarAlem("o Ki do morto vaza EM DOBRO (o segundo desconto do `if (f.dead)`)",
					drenoVivo > 0 && Math.Abs(drenoMorto - 2 * drenoVivo) < drenoVivo * 0.01,
					$"vivo {drenoVivo:0.####} / morto {drenoMorto:0.####}");

		// --- (2026-11-01, o pedido 220) O MORTO PAGA 25% MENOS KI -- *"tenha uma reduçao de 25% do uso de ki (de tudo, ate de gasto de
		// formas)"*. O mesmo par de fichas: o custo-base de toda tecnica, o soco, o voo e o escudo (os que moram no Core; o dreno da forma e
		// medido no tique, na familia do toque duplo no C). O vazamento do excesso, acima, NAO e uso: ele continua o do DM. ---
		Fighter vivoCusto = FichaDeDrenoDeKi(false), mortoCusto = FichaDeDrenoDeKi(true);
		static bool UmQuartoAMenos(double vivo, double morto) => vivo > 0 && Math.Abs(morto / vivo - Fighter.KiDoMorto) < 1e-9;
		double tecVivo = vivoCusto.BaseDrain(), tecMorto = mortoCusto.BaseDrain();
		double socoVivo = Jandirus.Core.Stats.Cansaco.KiDoSoco(vivoCusto, 1), socoMorto = Jandirus.Core.Stats.Cansaco.KiDoSoco(mortoCusto, 1);
		double vooVivo = Jandirus.Core.Stats.Cansaco.KiDoVooPorSegundo(vivoCusto, 10, false, true);
		double vooMorto = Jandirus.Core.Stats.Cansaco.KiDoVooPorSegundo(mortoCusto, 10, false, true);
		double escudoVivo = Jandirus.Core.Skills.Tecnicas.EscudoCustoKi(vivoCusto), escudoMorto = Jandirus.Core.Skills.Tecnicas.EscudoCustoKi(mortoCusto);
		AfirmarAlem("(220) **O MORTO PAGA 25% MENOS KI**: o custo-base de TODA tecnica (`BaseDrain`), o soco, o voo e o escudo saem a 75% do vivo",
					UmQuartoAMenos(tecVivo, tecMorto) && UmQuartoAMenos(socoVivo, socoMorto) && UmQuartoAMenos(vooVivo, vooMorto)
					&& UmQuartoAMenos(escudoVivo, escudoMorto),
					$"tecnica {tecVivo:0.####}/{tecMorto:0.####}; soco {socoVivo:0.####}/{socoMorto:0.####}; voo {vooVivo:0.####}/{vooMorto:0.####}; "
					+ $"escudo {escudoVivo:0.####}/{escudoMorto:0.####}");

		pl.Ficha.Ki = pl.Ficha.MaxKi;
		AfirmarAlem("...e o fantasma pode CORRER no Outro Mundo (a Serpentina e comprida)", PodeCorrer(pl, 0.033f));

		// (2026-11-02, o pedido 220) ...e a CORRIDA do morto custa 25% menos: o mesmo corpo, o mesmo passo, vivo e morto
		double CorridaDe(bool morto)
		{
			bool era = pl.Ficha.dead;
			pl.Ficha.dead = morto;
			pl.Ficha.Ki = pl.Ficha.MaxKi;
			double antes = pl.Ficha.Ki;
			PodeCorrer(pl, 0.1f);
			double gasto = antes - pl.Ficha.Ki;
			pl.Ficha.dead = era;
			return gasto;
		}
		double corridaViva = CorridaDe(false), corridaMorta = CorridaDe(true);
		AfirmarAlem("(220) ...e a CORRIDA do morto custa 25% menos que a do vivo",
					corridaViva > 0 && Math.Abs(corridaMorta / corridaViva - Fighter.KiDoMorto) < 1e-9,
					$"vivo {corridaViva:0.####} / morto {corridaMorta:0.####}");
		pl.Ficha.Ki = pl.Ficha.MaxKi;
	}

	// =====================================================================
	// 6b) (2026-12-07, o pedido 314) O MORTO NAO PERDE FOME
	// =====================================================================
	/// <summary>
	/// ============================ O TANQUE DO MORTO NAO CAI (dono, 2026-12-07, o pedido 314) ============================
	/// *"faca q morto n perca fome pq la n tem comida"*. O morto digere de um tanque cheio de faz-de-conta (`Nutricao.Digerir`): o vigor e o
	/// Ki da digestao continuam vindo (o pedido 220 fica), o tanque de verdade fica onde estava, e com ele vazio a digestao nao para. Os
	/// avisos de fome nao mentem pro morto: o "seu estomago ronca" do servidor, o aviso do T, a frase do treino que parou, o quanto falta
	/// e a frase da recusa do T e a linha "SEM COMIDA" da HUD. O VIVO e o contraste de cada regua: o dele e o de antes.
	/// ====================================================================================================
	/// </summary>
	private void OMortoNaoPerdeFome(ServerPlayer pl)
	{
		GD.Print("[alem] -- 6b) o morto nao perde fome (o pedido 314) --");
		static Fighter Estomago(bool estaMorto, double tanqueInicial, double vigorInicial)
		{
			var ficha = new Fighter { Race = "Human", BP = 1000, dead = estaMorto };
			ficha.Statify();
			ficha.CurrentNutrition = tanqueInicial;
			ficha.stamina = ficha.maxstamina * vigorInicial;
			ficha.Ki = ficha.MaxKi * 0.5;
			return ficha;
		}

		// --- o tanque, em 20 passadas do estomago (o vigor em 30%: ele nao enche no caminho) ---
		Fighter morto = Estomago(true, 30, 0.3), vivo = Estomago(false, 30, 0.3);
		double vigorDoMortoAntes = morto.stamina;
		for (int i = 0; i < 20; i++)
		{
			Jandirus.Core.Stats.Nutricao.Digerir(morto);
			Jandirus.Core.Stats.Nutricao.Digerir(vivo);
		}
		AfirmarAlem("314a. (o pedido 314) O TANQUE DO MORTO NAO CAI -- 20 passadas de digestao, e o tanque e o mesmo de antes (exato), com o vigor subindo",
					morto.CurrentNutrition == 30 && morto.stamina > vigorDoMortoAntes,
					$"tanque {morto.CurrentNutrition:R}; vigor {vigorDoMortoAntes:0.###} -> {morto.stamina:0.###}");
		AfirmarAlem("314b. (o pedido 314) ...E O DO VIVO CAI nas mesmas 20 passadas (o vivo e o de antes)",
					vivo.CurrentNutrition < 30, $"tanque {vivo.CurrentNutrition:0.###}");

		// --- o tanque VAZIO: o morto nao depende de comida, o vivo sim ---
		Fighter mortoVazio = Estomago(true, 0, 0.1), vivoVazio = Estomago(false, 0, 0.1);
		double kiDoMortoAntes = mortoVazio.Ki, vigorDoMortoVazioAntes = mortoVazio.stamina, vigorDoVivoVazioAntes = vivoVazio.stamina;
		(double vigorDoMorto, double kiDoMorto) = Jandirus.Core.Stats.Nutricao.Digerir(mortoVazio);
		(double vigorDoVivo, double kiDoVivo) = Jandirus.Core.Stats.Nutricao.Digerir(vivoVazio);
		AfirmarAlem("314c. (o pedido 314) O MORTO DE TANQUE VAZIO DIGERE COMO QUEM TEM COMIDA -- o vigor e o Ki voltam, e o tanque continua em 0",
					vigorDoMorto > 0 && kiDoMorto > 0 && mortoVazio.stamina > vigorDoMortoVazioAntes && mortoVazio.Ki > kiDoMortoAntes
					&& mortoVazio.CurrentNutrition == 0,
					$"vigor +{vigorDoMorto:0.####}, ki +{kiDoMorto:0.####}, tanque {mortoVazio.CurrentNutrition:R}");
		AfirmarAlem("314d. (o pedido 314) ...E O VIVO DE TANQUE VAZIO NAO -- sem comida o vigor dele nao volta, como antes",
					vigorDoVivo == 0 && kiDoVivo == 0 && vivoVazio.stamina == vigorDoVivoVazioAntes,
					$"vigor +{vigorDoVivo:0.####}, ki +{kiDoVivo:0.####}");

		// --- as frases do T (o quanto falta da recusa, e o treino que parou), pela conta de producao. A frase que FALA DE COMIDA: a palavra,
		// o "coma alguma coisa" ou o estomago "vazio" -- a do morto nao tem nenhum dos tres ---
		static bool FalaDeComida(string frase) =>
			frase.Contains("comida", StringComparison.Ordinal) || frase.Contains("coma ", StringComparison.Ordinal)
			|| frase.Contains("vazio", StringComparison.Ordinal);
		Fighter mortoExausto = Estomago(true, 0, 0.01), vivoExausto = Estomago(false, 0, 0.01);
		Fighter mortoComComida = Estomago(true, 30, 0.01), vivoComComida = Estomago(false, 30, 0.01);
		double faltaDoMorto = Jandirus.Core.Stats.Cansaco.SegundosAteAguentarTreinar(mortoExausto, SegundosPorFicha);
		double faltaDoVivo = Jandirus.Core.Stats.Cansaco.SegundosAteAguentarTreinar(vivoExausto, SegundosPorFicha);
		string recusaDoMorto = Jandirus.Core.Stats.Cansaco.FraseDoTreinoRecusado(faltaDoMorto, true);
		string recusaDoVivo = Jandirus.Core.Stats.Cansaco.FraseDoTreinoRecusado(faltaDoMorto, false);
		AfirmarAlem("314e. (o pedido 314) A RECUSA DO T DO MORTO EXAUSTO NAO FALA DE COMIDA -- o quanto falta e finito pro morto vazio (infinito pro vivo), "
					+ "e a frase do morto e so o quanto falta (a do vivo com o mesmo tempo, a de antes)",
					double.IsFinite(faltaDoMorto) && faltaDoMorto > 0 && !double.IsFinite(faltaDoVivo)
					&& recusaDoMorto.Contains("faltam uns", StringComparison.Ordinal) && !FalaDeComida(recusaDoMorto)
					&& recusaDoVivo.Contains("comida que recupera o vigor", StringComparison.Ordinal),
					$"morto {faltaDoMorto:0.#} s; vivo {faltaDoVivo} | {recusaDoMorto}");
		string parouDoMorto = Jandirus.Core.Stats.Cansaco.FraseDoTreinoQueParou(mortoExausto);
		AfirmarAlem("314f. (o pedido 314) O TREINO QUE PAROU NAO FALA DE COMIDA PRO MORTO -- o morto, vazio ou com comida, ouve a frase sem comida "
					+ "(o vivo vazio e o vivo com comida, as de antes)",
					parouDoMorto == Jandirus.Core.Stats.Cansaco.FraseDoTreinoQueParou(mortoComComida) && !FalaDeComida(parouDoMorto)
					&& Jandirus.Core.Stats.Cansaco.FraseDoTreinoQueParou(vivoExausto) != Jandirus.Core.Stats.Cansaco.FraseDoTreinoQueParou(vivoComComida)
					&& FalaDeComida(Jandirus.Core.Stats.Cansaco.FraseDoTreinoQueParou(vivoExausto))
					&& FalaDeComida(Jandirus.Core.Stats.Cansaco.FraseDoTreinoQueParou(vivoComComida)),
					parouDoMorto);

		// --- os avisos do servidor, no host (de tanque vazio, morto e vivo): o estomago de producao e o pedido do T. Tudo volta no fim ---
		Fighter fh = pl.Ficha;
		(bool Morto, double Tanque, double Vigor, double Ki, bool Fome, bool Luta, double Folego) guardado =
			(fh.dead, fh.CurrentNutrition, fh.stamina, fh.Ki, fh.Hungry, fh.IsInFight, fh.staminadeBuff);
		double relogioGuardado = _relogioDoEstomago.GetValueOrDefault(pl.Id), fomeGuardada = _fomeAcumulada.GetValueOrDefault(pl.Id);
		List<string>? escutaGuardada = EscutaDeAvisos;
		string Ronco(bool estaMorto)
		{
			fh.dead = estaMorto;
			fh.CurrentNutrition = 0;
			fh.stamina = fh.maxstamina * 0.2;   // abaixo do limiar da fome (25%): o vivo de estomago vazio ouve
			fh.Hungry = false;
			fh.IsInFight = false;
			EscutaDeAvisos = [];
			_relogioDoEstomago[pl.Id] = 0;
			TickDoEstomago(pl, Jandirus.Core.Stats.Nutricao.SegundosPorPassada / Math.Max(fh.Metabolism, 0.1));   // uma passada inteira
			return string.Join(" | ", EscutaDeAvisos);
		}
		(bool Aceitou, string Ouvido) PedidoDoT(bool estaMorto)
		{
			fh.dead = estaMorto;
			fh.CurrentNutrition = 0;
			fh.stamina = fh.maxstamina;   // o vigor cheio: o pedido passa, e so o aviso do estomago fica em jogo
			fh.IsInFight = false;
			EscutaDeAvisos = [];
			bool aceitou = PedidoDeTreinoAguenta(pl);
			return (aceitou, string.Join(" | ", EscutaDeAvisos));
		}
		(bool Aceitou, string Ouvido) PedidoDoTExausto(bool estaMorto)
		{
			fh.dead = estaMorto;
			fh.CurrentNutrition = estaMorto ? 0 : 30;   // o morto de tanque vazio; o vivo com comida (o quanto falta e finito pros dois)
			fh.stamina = fh.maxstamina * 0.01;   // abaixo dos 5% do corte: o pedido e recusado
			fh.IsInFight = false;
			EscutaDeAvisos = [];
			bool aceitou = PedidoDeTreinoAguenta(pl);
			return (aceitou, string.Join(" | ", EscutaDeAvisos));
		}
		string roncoDoMorto, roncoDoVivo;
		(bool Aceitou, string Ouvido) tDoMorto, tDoVivo, recusadoDoMorto, recusadoDoVivo;
		try
		{
			roncoDoMorto = Ronco(true);
			roncoDoVivo = Ronco(false);
			tDoMorto = PedidoDoT(true);
			tDoVivo = PedidoDoT(false);
			recusadoDoMorto = PedidoDoTExausto(true);
			recusadoDoVivo = PedidoDoTExausto(false);
		}
		finally
		{
			(fh.dead, fh.CurrentNutrition, fh.stamina, fh.Ki, fh.Hungry, fh.IsInFight, fh.staminadeBuff) = guardado;
			_relogioDoEstomago[pl.Id] = relogioGuardado;
			_fomeAcumulada[pl.Id] = fomeGuardada;
			EscutaDeAvisos = escutaGuardada;
		}
		AfirmarAlem("314g. (o pedido 314) O ESTOMAGO DO MORTO NAO RONCA -- a passada do estomago de producao nao avisa o morto de tanque vazio, e avisa o vivo",
					roncoDoMorto.Length == 0 && roncoDoVivo.Contains("ronca", StringComparison.Ordinal),
					$"morto [{roncoDoMorto}]; vivo [{roncoDoVivo}]");
		AfirmarAlem("314h. (o pedido 314) O T DO MORTO DE TANQUE VAZIO NAO TRAZ O AVISO DO ESTOMAGO VAZIO -- e o do vivo traz",
					tDoMorto.Aceitou && tDoVivo.Aceitou && !tDoMorto.Ouvido.Contains(Jandirus.Core.Stats.Cansaco.AvisoDoEstomagoVazio, StringComparison.Ordinal)
					&& tDoVivo.Ouvido.Contains(Jandirus.Core.Stats.Cansaco.AvisoDoEstomagoVazio, StringComparison.Ordinal),
					$"morto {tDoMorto}; vivo {tDoVivo}");
		AfirmarAlem("314i. (o pedido 314) A RECUSA DO T DE PRODUCAO NAO MANDA O MORTO COMER -- o morto exausto de tanque vazio ouve so o quanto falta, "
					+ "e o vivo exausto com comida ouve a frase de antes",
					!recusadoDoMorto.Aceitou && !recusadoDoVivo.Aceitou && recusadoDoMorto.Ouvido.Contains("faltam uns", StringComparison.Ordinal)
					&& !FalaDeComida(recusadoDoMorto.Ouvido) && recusadoDoVivo.Ouvido.Contains("comida que recupera o vigor", StringComparison.Ordinal),
					$"morto {recusadoDoMorto}; vivo {recusadoDoVivo}");

		// --- a linha da HUD: a funcao pura do painel (`Hud.AvisosDoCorpo`), com a ficha de um morto DE PE (de visita, o bit do passe do Enma:
		// o cadaver nao tem aviso nenhum) e o tanque vazio; o vivo e a mesma ficha sem os dois bits ---
		var mortoNaTela = new SheetState { Vigor = 50, VigorMax = 100, Nutricao = 0, NutricaoMax = 50, Estado = 2, Estado3 = 1 };
		SheetState vivoNaTela = mortoNaTela with { Estado = 0, Estado3 = 0 };
		bool linhaDoMorto = Jandirus.Client.Hud.AvisosDoCorpo(mortoNaTela).Exists(a => a.Texto == Jandirus.Client.Hud.AvisoDeSemComida);
		bool linhaDoVivo = Jandirus.Client.Hud.AvisosDoCorpo(vivoNaTela).Exists(a => a.Texto == Jandirus.Client.Hud.AvisoDeSemComida);
		AfirmarAlem("314j. (o pedido 314) A HUD NAO MANDA O MORTO COMER -- a linha SEM COMIDA nao aparece pro morto de pe de tanque vazio, e aparece pro vivo igual",
					!linhaDoMorto && linhaDoVivo, $"morto {linhaDoMorto}; vivo {linhaDoVivo}");
	}

	/// <summary>Duas fichas iguais menos pelo `dead` -- o par de controle do dreno de Ki.</summary>
	private static Fighter FichaDeDrenoDeKi(bool morto)
	{
		var f = new Fighter { Race = "Human", BP = 10_000 };
		f.Statify();

		// ============================ O RAMO TEM QUE SER O DO VAZAMENTO ============================
		// `PrecoDoExcesso` sai na primeira linha com `Ki <= MaxKi` (nao ha excesso a cobrar), e acima
		// do TETO SEGURO (`kicapacity`, que e ABSOLUTA) ele entra nos ramos que MACHUCAM -- e la o
		// dreno e outro, sem a linha do `dead`. O ponto que interessa e o do meio: acima de 100% e
		// dentro do seguro, onde o Ki so vaza devagar. O teto e cravado aqui pra a bancada nao
		// depender do `Statify` de uma raca (`1,3 * MaxKi * log(...)` pode cair de qualquer lado).
		// ======================================================================================
		f.kicapacity = f.MaxKi * 2;
		f.Ki = f.MaxKi * 1.05;
		f.overcharge = false;
		f.dead = morto;
		return f;
	}

	// =====================================================================
	// 7) DO ALEM NAO SE SAI ANDANDO
	// =====================================================================
	/// <summary>
	/// ============================ O `Aging.dm:123`, ESCRITO COMO RECUSA ============================
	/// O original acha o morto fora de lugar e o REBOCA de volta pro checkpoint. Aqui a regra e uma
	/// recusa na porta, porque rebocar depois e o pior dos dois: o jogador chega em Namek, ve o
	/// cenario carregar, e e puxado de volta -- que le como bug, e nao como regra.
	///
	/// E A OUTRA METADE DA MESMA FAMILIA: o morto PODE atravessar DENTRO do alem. A guarda antiga
	/// (`if (pl.Ficha.dead || pl.Ficha.KO) continue`) apagava o Ceu e o Inferno do jogo sem que nada
	/// reclamasse -- e o proprio `Alem.MortoDePe` ja descrevia, por escrito, um caso que ela tornava
	/// impossivel.
	/// ==========================================================================================
	/// </summary>
	private void DoAlemNaoSeSaiAndando(ServerPlayer pl)
	{
		GD.Print("[alem] -- 7) nao sair do alem --");

		// --- as passagens do alem, como estao no disco ---
		foreach (string nome in new[] { Alem.ZonaDoOutroMundo, Alem.ZonaDoCeu, Alem.ZonaDoInferno })
		{
			if (!_passagens.TryGetValue(nome, out List<Passagem>? lista) || lista.Count == 0)
			{
				AfirmarAlem($"'{nome}' tem passagem (senao o lugar e um beco sem saida)", false);
				continue;
			}
			AfirmarAlem($"todas as passagens de '{nome}' levam a outra zona do ALEM",
						lista.TrueForAll(p => Alem.EhOAlem(p.Zona)),
						string.Join(", ", lista.ConvertAll(p => p.Zona)));
		}

		// O CEU E O INFERNO SAO ALCANCAVEIS a pe a partir do Outro Mundo -- e e por isso que os cacos
		// de revivencia, o bonus do Kai no Ceu e o do Demonio no Inferno tem onde acontecer.
		if (_passagens.TryGetValue(Alem.ZonaDoOutroMundo, out List<Passagem>? doZ6))
		{
			AfirmarAlem("do Outro Mundo se alcanca o Ceu E o Inferno a pe",
						doZ6.Exists(p => p.Zona == Alem.ZonaDoCeu)
						&& doZ6.Exists(p => p.Zona == Alem.ZonaDoInferno));
		}

		// --- a recusa em si, com uma passagem que os mapas de hoje nao produzem ---
		// ELA E DEFENSIVA: nenhuma passagem existente sai do alem. E exatamente por isso que ela
		// precisa de bancada -- uma regra que nunca dispara e uma regra que ninguem ve apodrecer.
		var fuga = new Passagem { X = 0, Y = 0, Zona = SpawnZone.Name, Dx = 0, Dy = 0, Nome = "a Terra" };
		EscutaDeAvisos?.Clear();
		AfirmarAlem("o MORTO e recusado numa passagem que sairia do alem",
					OAlemNaoDeixaSair(pl, fuga));
		AfirmarAlem("...e ele LE por que (a recusa fala em estar morto)",
					string.Join(" | ", EscutaDeAvisos ?? []).Contains("morto"),
					string.Join(" | ", EscutaDeAvisos ?? []));

		var interna = new Passagem { X = 0, Y = 0, Zona = Alem.ZonaDoInferno, Dx = 0, Dy = 0, Nome = "Inferno" };
		AfirmarAlem("...mas NAO e recusado indo pro Inferno (a travessia de dentro continua livre)",
					!OAlemNaoDeixaSair(pl, interna));

		bool eraMorto = pl.Ficha.dead;
		pl.Ficha.dead = false;
		AfirmarAlem("...e o VIVO passa pelas duas (a regra e sobre estar morto, nao sobre o lugar)",
					!OAlemNaoDeixaSair(pl, fuga));
		pl.Ficha.dead = eraMorto;

		// --- e nao se decola de la ---
		EscutaDeAvisos?.Clear();
		Decolar(pl);
		AfirmarAlem("nao se DECOLA do Outro Mundo (ele nao fica no mapa do universo)",
					pl.Zone.Name == Alem.ZonaDoOutroMundo, pl.Zone.Name);
	}

	// =====================================================================
	// 8) A VOLTA -- o `ReviveMe()` do DM
	// =====================================================================
	/// <summary>
	/// ============================ 8) O ENMA E A VOLTA PAGA ============================
	/// Ate 2026-09-04 esta familia se chamava "a volta desfaz a morte" e AFIRMAVA o revive automatico
	/// de 60 s como correto -- o andaime `MsNoAlem`. O dono pediu o contrario: *"voce teria que ficar
	/// morto ate alguem te reviver com as esferas, ou juntar 1 milhao de zeni e pagar o Enma Daioh"*.
	/// O que se prova agora: nao ha volta por tempo; o Enma existe na mesa dele; longe dele nada
	/// acontece; sem o preco ele recusa; com o preco cobra e devolve o corpo INTEIRO ao berco; o vivo
	/// e enxotado; e o DEFEITO INJETADO (o Enma de graca) mostra que a prova do preco enxerga.
	///
	/// (2026-10-23) O PRECO E O DEBUFF, PELA REGRA DO DONO: *"diminua o preco de reviver no ceu pra 200k
	/// zeni, e faca com q ao reviver n tenha mais o debuff de bp"*. Ate aqui esta familia AFIRMAVA o
	/// milhao do DM e o debuff de 25% por uma hora (`SkyNPCs.dm:92`, `:194`); agora ela cobra os 200 mil
	/// do dono -- LITERAIS, a regua nao le a constante que prova (8c, 8d, 8e) --, o botao da mesa
	/// dizendo esse numero (8a, 8b), e o poder inteiro em tres reguas, uma por linha da regra de antes:
	/// o Enma nao ARMA o prazo (8f), quem volta tem o poder inteiro (8g), e o prazo que o save de quem
	/// pagou ate a v0.4.4 ainda traz nao corta nada (8h). O contra-exemplo e a regra de antes inteira
	/// de volta (`Alem.DebuffDoEnmaComoAntesDeTeste`): a mesma volta paga, e as tres REPROVAM.
	/// ==============================================================================
	/// </summary>
	private void OEnmaEAVoltaPaga(ServerPlayer pl)
	{
		GD.Print("[alem] -- 8) o Enma e a volta paga --");

		if (pl.Combate.Corpo.Achar("Perna esquerda") is { } perna) { perna.Decepado = true; perna.Vida = 0; }
		pl.Combate.SincronizarVida();

		AfirmarAlem("NAO HA VOLTA POR TEMPO: o relogio da morte esta trancado", pl.RelogioDaMorte == long.MaxValue);
		pl.RelogioDaMorte = 0;
		VenceuOPrazoDaMorte(pl);
		AfirmarAlem("...e mesmo com o relogio zerado (um relog antigo) o funil so o TRANCA de novo: continua morto, no Outro Mundo",
					pl.Ficha.dead && Alem.EhOAlem(pl.Zone) && pl.RelogioDaMorte == long.MaxValue,
					$"morto={pl.Ficha.dead} zona={pl.Zone.Name} relogio={pl.RelogioDaMorte}");

		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		Obra? enma = _noChao.FirstOrDefault(o => o.Tipo == Alem.TipoDoEnma && o.Zona.Equals(alem));
		AfirmarAlem("O ENMA DAIOH esta sentado na mesa dele (semeado no boot, `SkyNPCs.dm:59`)", enma != null);
		if (enma == null) return;
		AfirmarAlem("...como obra FIXA do mapa, densa e indestrutivel (um arremesso nao derruba o juiz)",
					enma.DoMapa && enma.Aparafusada && double.IsPositiveInfinity(enma.ArmaduraMax)
					&& _obras?.Get(Alem.TipoDoEnma) is { Densa: true, Construivel: false });
		AfirmarAlem("...e o menu E dele oferece ouvir e voltar a vida (`Interacoes.De`)",
					Interacoes.Aceita(Alem.TipoDoEnma, "enma_reviver") && Interacoes.Aceita(Alem.TipoDoEnma, "enma_ouvir"));
		{
			Vec2 cadeira = Alem.CadeiraDoEnma(MapaDaZonaOuCatalogo(alem)?.Height ?? 500);
			(_, int fileiraDaObra) = Jandirus.Core.Tech.CatalogoDeObras.Celula(enma.X, enma.Y);
			(_, int fileiraDaCadeira) = Jandirus.Core.Tech.CatalogoDeObras.Celula(cadeira.X, cadeira.Y);
			AfirmarAlem("...NA CADEIRA DO DM (mesma fileira, sem deslocamento vertical): quem o desenha por cima do trono "
						+ "e o cliente (`ObraDesenhada.AcimaDoJogador`, medido na `--velorio`)",
						fileiraDaObra == fileiraDaCadeira && _obras?.Get(Alem.TipoDoEnma)?.PixelY == 0,
						$"obra na fileira {fileiraDaObra}, cadeira na {fileiraDaCadeira}, PixelY={_obras?.Get(Alem.TipoDoEnma)?.PixelY}");
		}

		// O BOTAO DA MESA DIZ O PRECO DE VERDADE. O rotulo escreve o numero A MAO (ele e a chave do ingles no `lingua-en.json`) e o
		// preco mora em `Alem.PrecoDoReviveDoEnma`: quem mexer num tem de mexer no outro, e esta regua cobra os dois juntos.
		{
			Interacoes.Acao volta = Interacoes.De(Alem.TipoDoEnma).FirstOrDefault(a => a.Verbo == "enma_reviver");
			string preco = Alem.PrecoDoReviveDoEnma.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
			AfirmarAlem("8a. O BOTAO DA MESA DIZ O PRECO: o rotulo de \"enma_reviver\" e \"Voltar a vida (<o preco da constante> zeni)\"",
						volta.Rotulo == $"Voltar à vida ({preco} zeni)", $"rotulo '{volta.Rotulo}', preco {preco}");
			AfirmarAlem("8b. ...e a dica dele nao fala mais em corpo fraco (o dono, 2026-10-23): volta inteiro, com todo o poder",
						(volta.Dica ?? "").Contains("todo o seu poder") && !(volta.Dica ?? "").Contains("25%"), $"dica '{volta.Dica}'");
		}

		// LONGE DA MESA: nada acontece
		pl.Pos = new Vec2(enma.X + 20 * ZoneCollision.TileSize, enma.Y);
		pl.Ficha.Zeni = 2_000_000;
		EnmaReviverPorZeni(pl);
		AfirmarAlem("LONGE da mesa o pedido nao chega ao Enma: continua morto e com o zeni no bolso",
					pl.Ficha.dead && Math.Abs(pl.Ficha.Zeni - 2_000_000) < 1e-6);

		// O PRECO DO DONO, LITERAL de proposito: a regua nao le a constante que ela prova (o mutante que a devolvesse ao milhao
		// passaria por uma regua que perguntasse a `Alem.PrecoDoReviveDoEnma` quanto cobrar).
		const double PrecoDoDono = 200_000;   // o dono, 2026-10-23: *"diminua o preco de reviver no ceu pra 200k zeni"*

		// NA MESA, UM ZENI ABAIXO: recusa
		pl.Pos = new Vec2(enma.X + ZoneCollision.TileSize, enma.Y);
		pl.Ficha.Zeni = PrecoDoDono - 1;
		EnmaReviverPorZeni(pl);
		AfirmarAlem("8c. na mesa com 199.999 zeni (um abaixo dos 200 mil do dono) o Enma recusa (`SkyNPCs.dm:190`): continua morto, zeni intacto",
					pl.Ficha.dead && Math.Abs(pl.Ficha.Zeni - (PrecoDoDono - 1)) < 1e-6, $"morto={pl.Ficha.dead} zeni={pl.Ficha.Zeni:0}");

		// COM OS 200 MIL: a volta. O campo do prazo parte do zero (o que se mede e se o Enma o ARMA).
		pl.Ficha.Zeni = PrecoDoDono + 5;
		pl.Ficha.zeni_revive_debuff_until = 0;
		EnmaReviverPorZeni(pl);
		AfirmarAlem("8d. COM OS 200 MIL ele volta a vida (`enma_zeni_revive`; o preco do dono, 2026-10-23 -- o DM cobra 1 milhao)",
					!pl.Ficha.dead && !pl.Ficha.KO, $"morto={pl.Ficha.dead} KO={pl.Ficha.KO} zona={pl.Zone.Name}");
		AfirmarAlem("8e. ...o Enma cobrou exatamente 200.000", Math.Abs(pl.Ficha.Zeni - 5) < 1e-6, $"{pl.Ficha.Zeni}");
		AfirmarAlem("...e ele sai do Outro Mundo pro berco", !Alem.EhOAlem(pl.Zone), pl.Zone.Name);
		AfirmarAlem("...INTEIRO: a perna decepada voltou (a cura e da VOLTA, nao da morte)",
					pl.Combate.Corpo.Achar("Perna esquerda") is { Decepado: false });
		AfirmarAlem("...com a vida e o Ki cheios (`Revive()` do DM = `SpreadHeal(100)` + `Ki = MaxKi`)",
					pl.Ficha.HP >= 99.99 && pl.Ficha.Ki >= pl.Ficha.MaxKi - 1e-6,
					$"HP {pl.Ficha.HP:0.##} Ki {pl.Ficha.Ki:0}/{pl.Ficha.MaxKi:0}");

		// SEM O DEBUFF DE BP (o dono, 2026-10-23: *"faca com q ao reviver n tenha mais o debuff de bp"*). Uma regua por linha da regra
		// de antes: o Enma nao ARMA o prazo (8f); o poder de quem volta e o inteiro (8g); e o prazo de uma hora que o save de quem pagou
		// ate a v0.4.4 ainda traz -- LITERAL, 3.600.000 ms (`SkyNPCs.dm:194`) -- nao corta nada, sem relogar (8h).
		const long UmaHoraDoDm = 3_600_000;
		bool NaoArmou() => pl.Ficha.zeni_revive_debuff_until == 0;
		static bool Inteiro((double Com, double Sem) p) => p.Sem > 0 && Math.Abs(p.Com / p.Sem - 1) < 0.01;
		static string Razao((double Com, double Sem) p) => $"{p.Com:0.##} de {p.Sem:0.##} ({(p.Sem > 0 ? p.Com / p.Sem : 0):0.###})";
		AfirmarAlem("8f. SEM O DEBUFF: a volta paga nao arma prazo nenhum (`zeni_revive_debuff_until` continua zero)",
					NaoArmou(), $"prazo {pl.Ficha.zeni_revive_debuff_until - NowMs()} ms a frente");
		var daVolta = PoderComESemOPrazoDoEnma(pl, pl.Ficha.zeni_revive_debuff_until);
		AfirmarAlem("8g. ...e o poder de quem volta e o INTEIRO: o BP expresso dele e o do mesmo corpo sem prazo nenhum",
					Inteiro(daVolta), Razao(daVolta));
		var doSaveVelho = PoderComESemOPrazoDoEnma(pl, NowMs() + UmaHoraDoDm);
		AfirmarAlem("8h. O SAVE DE ANTES NAO CORTA: a hora de prazo que traz quem pagou o Enma ate a v0.4.4 deixa o poder inteiro",
					Inteiro(doSaveVelho), Razao(doSaveVelho));
		AfirmarAlem("...e o relogio da morte zerado", pl.RelogioDaMorte == 0);
		TickDasAureolas();
		AfirmarAlem("E A AUREOLA SOME SOZINHA -- ela nao tem linha propria no revive", !pl.EnvAureola);

		// O VIVO NA MESA: enxotado
		MoveToZone(pl.Id, alem, new Vec2(enma.X + ZoneCollision.TileSize, enma.Y));
		double zeniVivo = pl.Ficha.Zeni;
		EnmaReviverPorZeni(pl);
		AfirmarAlem("um VIVO na mesa e enxotado (`SkyNPCs.dm:151-153`): nada cobrado, nada mudado",
					!pl.Ficha.dead && Math.Abs(pl.Ficha.Zeni - zeniVivo) < 1e-6);

		// DEFEITO INJETADO: a regra de antes inteira (o prazo armado na volta e o corte de 25%). Morre de novo no Outro Mundo, paga de
		// novo, e as tres reguas do debuff, com a mesma conta, REPROVAM. O prazo que o defeito arma sai junto com ele.
		pl.Combate.Morrer(ignorarSeguro: true);
		pl.RelogioDaMorte = 0;
		VenceuOPrazoDaMorte(pl);
		pl.Pos = new Vec2(enma.X + ZoneCollision.TileSize, enma.Y);
		pl.Ficha.Zeni = PrecoDoDono + 5;
		pl.Ficha.zeni_revive_debuff_until = 0;
		bool voltouComODefeito, armouComODefeito;
		(double Com, double Sem) daVoltaComODefeito, doSaveVelhoComODefeito;
		Alem.DebuffDoEnmaComoAntesDeTeste = true;
		try
		{
			EnmaReviverPorZeni(pl);
			voltouComODefeito = !pl.Ficha.dead;
			armouComODefeito = !NaoArmou();
			daVoltaComODefeito = PoderComESemOPrazoDoEnma(pl, pl.Ficha.zeni_revive_debuff_until);
			doSaveVelhoComODefeito = PoderComESemOPrazoDoEnma(pl, NowMs() + UmaHoraDoDm);
		}
		finally
		{
			Alem.DebuffDoEnmaComoAntesDeTeste = false;
			pl.Ficha.zeni_revive_debuff_until = 0;
		}
		AfirmarAlem("(defeito injetado: a regra de antes, o debuff do DM) a mesma volta paga ARMA uma hora de prazo -- a regua 8f REPROVA",
					voltouComODefeito && armouComODefeito, $"voltou={voltouComODefeito} armou={armouComODefeito}");
		AfirmarAlem("(defeito injetado: a regra de antes) ...e quem volta fica com um quarto do poder -- a regua 8g REPROVA",
					!Inteiro(daVoltaComODefeito) && Math.Abs(daVoltaComODefeito.Com / Math.Max(daVoltaComODefeito.Sem, 1e-9) - 0.25) < 0.03,
					Razao(daVoltaComODefeito));
		AfirmarAlem("(defeito injetado: a regra de antes) ...e a hora de prazo do save de antes corta o poder a um quarto -- a regua 8h REPROVA",
					!Inteiro(doSaveVelhoComODefeito) && Math.Abs(doSaveVelhoComODefeito.Com / Math.Max(doSaveVelhoComODefeito.Sem, 1e-9) - 0.25) < 0.03,
					Razao(doSaveVelhoComODefeito));

		// DEFEITO INJETADO: o Enma de graca. Morre de novo no Outro Mundo e o crivo do preco e o que segura. (Vivo de volta a mesa
		// ANTES de morrer, como depois do "vivo enxotado": morrer no berco faria a viagem largar um cadaver la, ao lado de onde a
		// familia 9 exige a alma como o UNICO morto ao alcance do Revive.)
		MoveToZone(pl.Id, alem, new Vec2(enma.X + ZoneCollision.TileSize, enma.Y));
		pl.Combate.Morrer(ignorarSeguro: true);
		pl.RelogioDaMorte = 0;
		VenceuOPrazoDaMorte(pl);
		pl.Pos = new Vec2(enma.X + ZoneCollision.TileSize, enma.Y);
		pl.Ficha.Zeni = 0;
		EnmaReviverPorZeni(pl);
		AfirmarAlem("CONTRA-EXEMPLO: morto de novo, sem zeni e sem defeito, continua morto", pl.Ficha.dead);
		EnmaNaoCobraDeTeste = true;
		try { EnmaReviverPorZeni(pl); }
		finally { EnmaNaoCobraDeTeste = false; }
		AfirmarAlem("DEFEITO INJETADO (o Enma sem cobrar): com ZERO zeni ele revive -- a prova 'sem o preco recusa' ficaria vermelha (a bancada enxerga o preco)",
					!pl.Ficha.dead);
	}

	/// <summary>
	/// O BP EXPRESSO DESTE CORPO com este prazo do Enma no campo, e com o campo zerado -- a mesma conta de producao (`PowerLevel`), no
	/// instante de agora. COM BP DE GENTE GRANDE: o host desta bancada nasce com BP ~8, e `Round(2 * 0,25)` da zero -- a razao mediria
	/// arredondamento, e nao o corte. Devolve o corpo como estava (BP, prazo e a conta refeita).
	/// </summary>
	private (double Com, double Sem) PoderComESemOPrazoDoEnma(ServerPlayer pl, long prazo)
	{
		double bpGuardado = pl.Ficha.BP;
		long prazoGuardado = pl.Ficha.zeni_revive_debuff_until;
		long agora = NowMs();
		try
		{
			pl.Ficha.BP = 100_000;
			pl.Ficha.Statify();
			pl.Ficha.zeni_revive_debuff_until = prazo;
			pl.Ficha.PowerLevel(agoraMs: agora);
			double com = pl.Ficha.expressedBP;
			pl.Ficha.zeni_revive_debuff_until = 0;
			pl.Ficha.PowerLevel(agoraMs: agora);
			return (com, pl.Ficha.expressedBP);
		}
		finally
		{
			pl.Ficha.zeni_revive_debuff_until = prazoGuardado;
			pl.Ficha.BP = bpGuardado;
			pl.Ficha.Statify();
			pl.Ficha.PowerLevel(agoraMs: agora);
		}
	}

	private void OCorpoQueFicaEOPrecoDoRevive(ServerPlayer pl, List<ServerPlayer> forjados, ZoneKey zonaDosVivos, Vec2 pontoDosVivos)
	{
		GD.Print("[alem] -- 9) o corpo que fica (Keep_Body) e o preco do Revive de cargo --");

		ServerPlayer ForjarMorto(int i, string nome)
		{
			var novo = new ServerPlayer
			{
				Id = IdBaseDoAlemDeTeste + i,
				Peer = null,                       // <- e o que impede o `Persistir` de tocar o disco
				Name = nome,
				Race = "Human",
				Genero = "Male",
				Idade = 25,
				Zone = pl.Zone,
				Pos = pl.Pos,
				Conta = $"bancada_alem_{i}",
				Slot = 0,
				Ficha = new Fighter { Race = "Human", BP = 1000 },
				Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			novo.Ficha.Class = "Normal";
			PorNoMundo(novo);
			forjados.Add(novo);
			return novo;
		}

		// ---- A MONTAGEM: o host VIVO, em casa ---------------------------------
		// Esta familia roda depois da do fantasma, da das paredes e da das portas, e elas deixam o host MORTO
		// no Outro Mundo. La o `PassoDaMorte` sai na primeira linha ("quem ja esta no Outro Mundo nao tem
		// prazo") sem perguntar pelo `KeepsBody`: as reguas abaixo passavam sem medir nada -- "o corpo nao
		// viaja" comparava o Outro Mundo com ele mesmo. O host volta VIVO pra zona de onde entrou, pela porta
		// de zona, OITO TILES AO LADO do ponto de entrada: ali jazem o cadaver da familia 4 e os corpos
		// forjados da 3, e o `Revive` da segunda metade pega o morto MAIS PERTO.
		pl.Combate.Reviver();
		pl.RelogioDaMorte = 0;
		Vec2 aoLado = pontoDosVivos + new Vec2(8 * ZoneCollision.TileSize, 0);
		Vec2 ondeCai = MapaDaZonaOuCatalogo(zonaDosVivos)?.PontoLivrePerto(aoLado) ?? aoLado;
		MoveToZone(pl.Id, zonaDosVivos, ondeCai);
		TickDasAureolas();
		AfirmarAlem("(montagem) o host comeca VIVO, sem auréola e FORA do Outro Mundo (la o `PassoDaMorte` nem pergunta pelo `KeepsBody`)",
					!pl.Ficha.dead && !pl.EnvAureola && !Alem.EhOAlem(pl.Zone),
					$"morto={pl.Ficha.dead} auréola={pl.EnvAureola} zona={pl.Zone.Name}");

		// ---- KEEP_BODY: o corpo fica ----------------------------------------
		ZoneKey vivos = pl.Zone;
		var cadaveresDeAntes = new HashSet<int>(ZoneList(vivos.Hash).Where(o => o.ECadaver).Select(o => o.Id));
		pl.Ficha.KeepsBody = true;
		pl.Ficha.Ki = pl.Ficha.MaxKi;
		pl.MorteJaViajou = false;
		pl.Combate.Morrer(ignorarSeguro: true);

		// O PRAZO DOS 2 S VENCE, que e quando o tique chama a triagem. Sem isto o relogio que o `Morrer` armou
		// continuaria no futuro, e um `PassoDaMorte` que esquecesse de rearmar passaria na regua do relogio.
		pl.RelogioDaMorte = 0;
		VenceuOPrazoDaMorte(pl);
		AfirmarAlem("KEEP_BODY: vencido o prazo, o corpo NAO viaja -- ele fica no mundo dos vivos",
					pl.Zone.Equals(vivos) && pl.Ficha.dead, pl.Zone.Name);

		TickDasAureolas();
		AfirmarAlem("...e a auréola acende MESMO SEM VIAGEM (e ela que denuncia o morto entre os vivos)",
					pl.EnvAureola && pl.Zone.Equals(vivos), $"auréola={pl.EnvAureola} zona={pl.Zone.Name}");
		// "Desligado" e o `long.MaxValue` da triagem e da viagem: a pergunta nunca mais seria refeita.
		AfirmarAlem("...e o relogio foi REARMADO, e nao desligado (a condicao do DM e continua)",
					pl.RelogioDaMorte > NowMs() && pl.RelogioDaMorte != long.MaxValue,
					pl.RelogioDaMorte == long.MaxValue ? "desligado" : $"{pl.RelogioDaMorte - NowMs()} ms");

		// ---- ...e o Ki abaixo de um sexto o leva ----------------------------
		pl.Ficha.Ki = pl.Ficha.MaxKi / 6 - 1;
		pl.RelogioDaMorte = 0;
		VenceuOPrazoDaMorte(pl);
		AfirmarAlem("...MAS com o Ki abaixo de um sexto o mesmo prazo o leva pro Outro Mundo",
					Alem.EhOAlem(pl.Zone), pl.Zone.Name);

		// O CADAVER QUE A VIAGEM DEIXOU SAI DO MUNDO: o host volta pro mesmo ponto, e o `Revive` pegaria
		// esse corpo no lugar da alma.
		foreach (ServerPlayer c in ZoneList(vivos.Hash).Where(o => o.ECadaver && !cadaveresDeAntes.Contains(o.Id)).ToList())
			DesfazerOCadaver(c);

		// O HOST VOLTA VIVO PRA SEGUNDA METADE. O `finally` da bancada tambem devolveria, mas o
		// `Revive` precisa de um VIVO pra usar a tecnica -- e um morto nao ressuscita ninguem.
		pl.Ficha.KeepsBody = false;
		pl.Combate.Reviver();
		pl.RelogioDaMorte = 0;
		MoveToZone(pl.Id, vivos, ondeCai);
		pl.Ficha.Ki = pl.Ficha.MaxKi;

		// ---- O REVIVE DE CARGO: a primeira volta e de graca ----------------
		pl.Livro?.DarComoEnsinada("/datum/skill/rank/Revive");

		ServerPlayer alma = ForjarMorto(7, "bancada: alma");
		alma.Pos = pl.Pos;
		alma.Combate.Morrer(ignorarSeguro: true);
		AfirmarAlem("PRECONDICAO: ha um morto colado no host -- o UNICO ao alcance do Revive --, e ele nunca voltou",
					alma.Ficha.dead && alma.Ficha.ResurrectedCount == 0
					&& AlvoDeTecnica(pl, RaioDeUmTileG4, o => o.Ficha.dead) == alma);

		RessuscitarG4(pl);
		AfirmarAlem("REVIVE DE CARGO: a alma volta a vida", !alma.Ficha.dead);
		AfirmarAlem("...e a volta e CONTADA (`M.ResurrectedCount += 1`)",
					alma.Ficha.ResurrectedCount == 1, $"{alma.Ficha.ResurrectedCount}");
		// (2026-10-29, o pedido 165) o dono: *"faça o revive tanto de kaio quanto dos ranks matarem o usuario, e n ser possivel usar enquanto morto"*
		AfirmarAlem("(pedido 165) **...E QUEM RESSUSCITOU MORRE NO LUGAR -- JA NA PRIMEIRA VOLTA** (no DM so a segunda cobrava)", pl.Ficha.dead);

		// ---- e MORTO ninguem usa o Revive ----------------------------------
		alma.Combate.Morrer(ignorarSeguro: true);
		List<string> doMorto = Ouvir(() => RessuscitarG4(pl));
		AfirmarAlem("(pedido 165) **E MORTO NAO SE USA O REVIVE** (*\"e n ser possivel usar enquanto morto\"*): a alma continua morta, e quem tentou ouve por que",
					pl.Ficha.dead && alma.Ficha.dead && Disse(doMorto, "precisa estar vivo"), Ultimos(doMorto));

		// ---- ...e a segunda volta tambem cobra -----------------------------
		// NO MUNDO DOS VIVOS o `Revive` puxa a alma aos pes de quem a trouxe (`PuxarParaG4`), e e ali que ela
		// morre de novo: a segunda volta a acha sem ajuda da bancada. (Revivida dentro do Outro Mundo ela
		// acordaria no berco -- era por isso que aqui havia um `MoveToZone` da alma.)
		pl.Combate.Reviver();
		pl.RelogioDaMorte = 0;
		RessuscitarG4(pl);
		AfirmarAlem("...a SEGUNDA volta da mesma alma tambem acontece",
					!alma.Ficha.dead && alma.Ficha.ResurrectedCount == 2,
					$"{alma.Ficha.ResurrectedCount}");
		AfirmarAlem("...e quem ressuscitou MORRE no lugar de novo (`usr.dead=1`, `OtherworldRankSkills.dm:243`)",
					pl.Ficha.dead);

		// ---- E A SKILL RACIAL (a de Kai) TAMBEM COBRA desde 2026-10-29 -- e continua sem contar a volta ----
		pl.Combate.Reviver();
		pl.RelogioDaMorte = 0;
		pl.Livro?.Esquecer("/datum/skill/rank/Revive");
		alma.Combate.Morrer(ignorarSeguro: true);
		int antes = alma.Ficha.ResurrectedCount;
		RessuscitarG4(pl);
		AfirmarAlem("SEM a skill de CARGO no livro, a mesma tecla ressuscita e NAO conta a volta",
					!alma.Ficha.dead && alma.Ficha.ResurrectedCount == antes,
					$"{antes} -> {alma.Ficha.ResurrectedCount}");
		AfirmarAlem("(pedido 165) **...E A DE KAI TAMBEM MATA QUEM USA** (*\"tanto de kaio quanto dos ranks\"*)", pl.Ficha.dead);

		// o host volta vivo pro resto da bancada
		pl.Combate.Reviver();
		pl.RelogioDaMorte = 0;
	}

	// =====================================================================
	// 9. O FANTASMA: REGENERA, LUTA E "MORRE" DE NOVO
	// =====================================================================
	/// <summary>
	/// ============================ O DONO, 2026-09-04 ============================
	/// *"ao morrer voce acorda no outro mundo 100% curado de tudo, porem caso fique ferido no outro
	/// mundo por lutas la, voce regenera normal fora de combate"* -- e, antes: *"morto a regeneracao
	/// nunca acontece, o personagem fica parado pq ta mt ferido mas nunca recupera os membros"*.
	///
	/// Tres coisas, cada uma com o avesso ao lado:
	///   * REGENERA fora de combate (e nao em combate, e nao com o defeito injetado, e o cadaver nao);
	///   * LUTA: `PodeAtacar` de pe, e ele nao e cadaver pro filtro de alvo (o cadaver e recusado nos dois);
	///   * "MORRE" DE NOVO sem morrer: `Death.dm:113-118` -- curado, mesa do Enma, `KO(20)`.
	/// ==========================================================================
	/// </summary>
	private void OFantasmaRegeneraLutaEMorreDeNovo(ServerPlayer pl)
	{
		GD.Print("[alem] -- 9) o fantasma regenera, luta e 'morre' de novo --");
		CombatState c = pl.Combate;
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		ZoneKey deOnde = pl.Zone;

		// (montagem) vivo no berco -> morre -> viaja pelo caminho de producao. A energia da cura e a do
		// vivo: fome e vigor acima do 1% que `Regeneracao.TemEnergia` cobra.
		if (pl.Ficha.dead) { pl.Combate.Reviver(); pl.Ficha.dead = false; }
		pl.Ficha.stamina = Math.Max(pl.Ficha.stamina, pl.Ficha.maxstamina * 0.5);
		pl.Ficha.CurrentNutrition = Math.Max(pl.Ficha.CurrentNutrition, 50);
		pl.Combate.Morrer(ignorarSeguro: true);
		PassoDaMorte(pl);
		AfirmarAlem("(montagem) o fantasma esta DE PE no Outro Mundo, inteiro",
					pl.Ficha.dead && pl.MortoDePe && Alem.EhOAlem(pl.Zone) && pl.Ficha.HP >= 99.99,
					$"morto={pl.Ficha.dead} dePe={pl.MortoDePe} zona={pl.Zone.Name} hp={pl.Ficha.HP:0.##}");
		ServerPlayer? cadaver = ZoneList(deOnde.Hash).FirstOrDefault(o => o.Ficha.dead && !o.MortoDePe
																	   && o.Name == Cadaver.NomeDo(pl.Name));
		AfirmarAlem("(montagem) o cadaver ficou no mundo dos vivos", cadaver != null);

		// ---- 9a) REGENERA fora de combate ----
		BodyPart braco = c.Corpo.Achar("Braco esquerdo")!;
		braco.Vida = braco.VidaMax * 0.2;
		c.SincronizarVida();
		double antes = braco.Vida;
		c.EmCombate = 0;
		for (int i = 0; i < 10; i++) RegenerarPassivo(pl, 0.5);
		AfirmarAlem("FERIDO NO OUTRO MUNDO, o fantasma REGENERA fora de combate como um vivo "
					+ "(o `pl.Ficha.dead` cru do `RegenerarPassivo` trancava tambem ele)",
					braco.Vida > antes + 0.01, $"{antes:0.##} -> {braco.Vida:0.##}");

		braco.Vida = braco.VidaMax * 0.2;
		c.SincronizarVida();
		antes = braco.Vida;
		c.EmCombate = 10;
		for (int i = 0; i < 10; i++) RegenerarPassivo(pl, 0.5);
		AfirmarAlem("...e EM COMBATE nao (a MESMA regra do vivo, `Regeneracao.PodeCurar` -- nada de regra nova pra morto)",
					Math.Abs(braco.Vida - antes) < 0.01, $"{antes:0.##} -> {braco.Vida:0.##}");
		c.EmCombate = 0;

		MortoNaoRegeneraDeTeste = true;
		antes = braco.Vida;
		for (int i = 0; i < 10; i++) RegenerarPassivo(pl, 0.5);
		MortoNaoRegeneraDeTeste = false;
		AfirmarAlem("(contraprova) com `MortoNaoRegeneraDeTeste` a cura do fantasma PARA -- a prova de cima e sensivel",
					Math.Abs(braco.Vida - antes) < 0.01, $"{antes:0.##} -> {braco.Vida:0.##}");

		if (cadaver != null)
		{
			BodyPart bracoDoCadaver = cadaver.Combate.Corpo.Achar("Braco esquerdo")!;
			bracoDoCadaver.Vida = bracoDoCadaver.VidaMax * 0.2;
			cadaver.Combate.SincronizarVida();
			double antesCad = bracoDoCadaver.Vida;
			cadaver.Combate.EmCombate = 0;
			for (int i = 0; i < 10; i++) RegenerarPassivo(cadaver, 0.5);
			AfirmarAlem("...enquanto o CADAVER dos 2 s NAO regenera: ele e a foto de como caiu (`EhCadaver`)",
						Math.Abs(bracoDoCadaver.Vida - antesCad) < 0.01, $"{antesCad:0.##} -> {bracoDoCadaver.Vida:0.##}");
		}
		braco.Vida = braco.VidaMax;
		c.SincronizarVida();

		// ---- 9b) LUTA ----
		AfirmarAlem("O FANTASMA PODE SOCAR (`PodeAtacar`): o `Death()` do DM nao olha `dead`, e o Outro Mundo "
					+ "tem `Afterlife_Fighter` (`NPClist.dm:324`) pra brigar",
					c.PodeAtacar());
		AfirmarAlem("...e pode APANHAR: ele nao e cadaver pro filtro de alvo (`EhCadaver`)", !EhCadaver(pl));
		AfirmarAlem("...enquanto o cadaver nao soca nem apanha (o avesso, no mesmo instante)",
					cadaver != null && !cadaver.Combate.PodeAtacar() && EhCadaver(cadaver));

		// ---- 9b') A TECLA C, O T E O M -- o dono: "movimentos, meditacao etc nao funcionam" ----
		// `SabeReunir` le `MeditateGivesKiRegen` (o efeito do Ki Unlocked); liga-se o campo, e nao a skill,
		// porque a skill so vira campo pelo `AplicarEfeitos` -- e o que se mede aqui e a tecla C do morto.
		double reuniaAntes = pl.Ficha.MeditateGivesKiRegen;
		if (reuniaAntes == 0) pl.Ficha.MeditateGivesKiRegen = 1;
		Carregar(pl, true);
		AfirmarAlem("O FANTASMA REUNE ENERGIA (tecla C): `Carregar` aceita o morto de pe -- o `dead` cru "
					+ "do `Carregar`/`CargaDeKi.Passo` o deixava mudo",
					pl.Carregando);

		// ...E CONTINUA REUNINDO DEPOIS DO TIQUE. O `Carregar` aceitava e o `TickDaCarga` derrubava no
		// tique seguinte pelo `dead` cru: a checagem de cima passava com a tecla morta em jogo.
		{
			double kiDeAntes = pl.Ficha.Ki, vigorDeAntes = pl.Ficha.stamina;
			bool movendoDeAntes = pl.Moving;
			pl.Moving = false;
			pl.Ficha.Ki = pl.Ficha.MaxKi * 0.5;
			pl.Ficha.stamina = Math.Max(pl.Ficha.stamina, pl.Ficha.maxstamina * 0.5);
			for (int i = 0; i < 5; i++) TickDaCarga(pl, 0.1);
			AfirmarAlem("...E CONTINUA REUNINDO NO TIQUE: depois de meio segundo de `TickDaCarga` a carga do "
						+ "fantasma segue de pe e no estagio de encher o tanque",
						pl.Carregando && pl.EstagioDaCarga == Jandirus.Core.Combat.EstagioDaCarga.Enchendo,
						$"carregando={pl.Carregando} estagio={pl.EstagioDaCarga}");
			CargaDoMortoCaiNoTiqueDeTeste = true;
			try
			{
				TickDaCarga(pl, 0.1);
				AfirmarAlem("(defeito injetado: o `dead` cru de volta no tique) a carga do fantasma cai no tique "
							+ "seguinte -- a regua sabe reprovar", !pl.Carregando);
			}
			finally { CargaDoMortoCaiNoTiqueDeTeste = false; }
			pl.Moving = movendoDeAntes;
			pl.Ficha.Ki = kiDeAntes;
			pl.Ficha.stamina = vigorDeAntes;
		}
		Carregar(pl, false);
		if (cadaver != null)
		{
			double reuniaCad = cadaver.Ficha.MeditateGivesKiRegen;
			if (reuniaCad == 0) cadaver.Ficha.MeditateGivesKiRegen = 1;
			Carregar(cadaver, true);
			AfirmarAlem("...e o cadaver nao (o avesso)", !cadaver.Carregando);
			Carregar(cadaver, false);
			cadaver.Ficha.MeditateGivesKiRegen = reuniaCad;
		}
		pl.Ficha.MeditateGivesKiRegen = reuniaAntes;

		// ---- 9b'') O TOQUE DUPLO NO C -- o dono (2026-10-10): "dps de morrer n da pra apertar C, diz q to caido" ----
		// A carga (acima) ja aceitava o fantasma; a ESCADA DE FORMAS nao: as quatro perguntas dela liam o
		// `dead` cru. Aqui se cobra a regra (`CaidoPraForma`) e as duas pontas que o jogador sente: o que o
		// servidor responde ao pedido, e o tique que desfaz a forma de quem "caiu".
		//
		// A ESCUTA AMBIENTE VOLTA NO FIM: o `Ouvir` desliga a escuta ao sair (`EscutaDeAvisos = null`), e esta
		// bancada inteira roda sobre UMA escuta ligada la em cima -- a prova da barreira espiritual, adiante,
		// ficava surda e reprovava por culpa deste trecho.
		List<string>? escutaDaBancada = EscutaDeAvisos;
		AfirmarAlem("O FANTASMA DE PE NAO ESTA CAIDO pra escada de formas (o toque duplo no C, as teclas de forma, a aba Forms)",
					!CaidoPraForma(pl));
		List<string> aoPedir = Ouvir(() => Transformar(pl, subir: true));
		AfirmarAlem("...e ao pedir pra subir ele NAO ouve \"nao da, caido\" (o que ele ouve e a porta da forma, como um vivo)",
					!Disse(aoPedir, "caido"), string.Join(" | ", aoPedir));

		Jandirus.Core.Forms.FormaDef? degrau = Jandirus.Core.Forms.Catalogo.Todas
			.FirstOrDefault(d => d.Id != Jandirus.Core.Forms.Catalogo.IdBase && pl.Forma.NoCaminhoDoC(d));
		string formaAntes = pl.Forma.Atual;
		if (degrau != null)
		{
			pl.Forma.Entrar(degrau.Id);
			List<string> noTique = Ouvir(() => TickDaForma(pl, 0.1));
			AfirmarAlem("...e o tique NAO desfaz a forma dele por \"cair\" (no DM o morto sustenta a forma ate sem vigor)",
						!Disse(noTique, "voce cai"), string.Join(" | ", noTique));

			MortoNaoTransformaDeTeste = true;
			pl.Forma.Entrar(degrau.Id);
			List<string> comDefeito = Ouvir(() => TickDaForma(pl, 0.1));
			List<string> pedidoComDefeito = Ouvir(() => Transformar(pl, subir: true));
			MortoNaoTransformaDeTeste = false;
			AfirmarAlem("(contraprova) com `MortoNaoTransformaDeTeste` as mesmas reguas REPROVAM: o tique desfaz a forma e o pedido ouve \"caido\"",
						Disse(comDefeito, "voce cai") && Disse(pedidoComDefeito, "caido"),
						$"tique: {string.Join(" | ", comDefeito)} || pedido: {string.Join(" | ", pedidoComDefeito)}");
			// (2026-11-01, o pedido 220) O MORTO PAGA 25% MENOS NO DRENO DA FORMA -- *"(de tudo, ate de gasto de formas)"*: o mesmo corpo,
			// um degrau que drena, um segundo de tique vivo e um morto -- com a MAESTRIA de antes nos dois (o segundo de tique sobe a maestria,
			// e o dreno cai com ela)
			Jandirus.Core.Forms.FormaDef? comDreno = Jandirus.Core.Forms.Catalogo.Todas
				.FirstOrDefault(d => d.Id != Jandirus.Core.Forms.Catalogo.IdBase && d.Dreno.Length > 0 && pl.Forma.NoCaminhoDoC(d));
			if (comDreno != null)
			{
				double maestriaAntes = pl.Forma.Maestria.De(comDreno.Id);
				(double Gasto, string Conta) DrenoDeUmSegundo(bool morto)
				{
					bool era = pl.Ficha.dead;
					pl.Ficha.dead = morto;
					pl.Forma.Entrar(comDreno.Id);
					// (r5) O PRIMEIRO TIQUE DEPOIS DO `Entrar` APLICA A FORMA NA FICHA: o teto de Ki sobe com ela (a r4 leu o vivo, medido primeiro,
					// com o teto de antes, 140, e o tique o levou a 280 com o Ki junto -- um "gasto" de -67,9). Um tique de aquecimento, de tanque
					// cheio (vazio a forma cairia), e so depois a maestria de antes, o meio tanque e a medida.
					pl.Ficha.Ki = pl.Ficha.MaxKi;
					Ouvir(() => TickDaForma(pl, 0.01));
					pl.Forma.Maestria.Por(comDreno.Id, maestriaAntes);
					// UM TIQUE DE CENTESIMO, a meio tanque, medido pelo Ki de ANTES: o corpo desta bancada tem ~140 de Ki maximo, e o dreno da forma
					// em pontos por SEGUNDO passa disso -- na r1, na r2 e na r3 os dois (vivo e morto) iam a zero no primeiro tique, a forma se
					// desfazia e a conta media outra coisa (o "pontos/s 0" da r3 era a forma ja desfeita). As parcelas sao lidas ANTES do tique.
					pl.Ficha.Ki = pl.Ficha.MaxKi * 0.5;
					double kiAntes = pl.Ficha.Ki;
					string conta = $"pontos/s {pl.Forma.PontosDeDrenoPorSegundo(LiberacaoDoPoder(pl)):0.###}, liberacao {LiberacaoDoPoder(pl):0.##}, "
								   + $"racial {pl.Racial.Efeito.Dreno:0.##}, fator {pl.Ficha.FatorDeKiDoEstado:0.##}, teto {pl.Ficha.MaxKi:0}";
					Ouvir(() => TickDaForma(pl, 0.01));
					double gasto = kiAntes - pl.Ficha.Ki;
					pl.Ficha.dead = era;
					return (gasto, conta);
				}
				(double drenoVivo, string contaViva) = DrenoDeUmSegundo(false);
				(double drenoMorto, string contaMorta) = DrenoDeUmSegundo(true);
				pl.Forma.Maestria.Por(comDreno.Id, maestriaAntes);
				AfirmarAlem("(220) **O MORTO PAGA 25% MENOS NO DRENO DA FORMA** (*\"ate de gasto de formas\"*): o mesmo degrau, um tique de 0,01 s",
							drenoVivo > 0 && Math.Abs(drenoMorto / drenoVivo - Fighter.KiDoMorto) < 0.02,
							$"{comDreno.Id}: vivo {drenoVivo:0.####} ({contaViva}) / morto {drenoMorto:0.####} ({contaMorta})");
			}
			else AfirmarAlem("(montagem) ha um degrau de forma que drena no caminho do C deste corpo", false);
			pl.Ficha.Ki = pl.Ficha.MaxKi;
			if (pl.Forma.Atual != formaAntes) pl.Forma.Entrar(formaAntes);
		}
		else AfirmarAlem("(montagem) ha um degrau de forma no caminho do C deste corpo", false);

		bool koAntes = pl.Ficha.KO;
		pl.Ficha.KO = true;
		bool nocauteadoCai = CaidoPraForma(pl);
		pl.Ficha.KO = koAntes;
		AfirmarAlem("o NOCAUTEADO continua caido pra ela, e o CADAVER tambem (o avesso, no mesmo instante)",
					nocauteadoCai && cadaver != null && CaidoPraForma(cadaver));
		EscutaDeAvisos = escutaDaBancada;

		pl.Ficha.train = true;
		AfirmarAlem("O FANTASMA TREINA (tecla T): a pose do morto de pe com `train` e `Treinando`, e nao `Nocauteado`",
					pl.Pose(NowMs(), false) == Protocol.Pose.Treinando, pl.Pose(NowMs(), false).ToString());
		pl.Ficha.train = false;
		pl.Ficha.med = true;
		AfirmarAlem("...e MEDITA (tecla M): pose `Meditando`",
					pl.Pose(NowMs(), false) == Protocol.Pose.Meditando, pl.Pose(NowMs(), false).ToString());
		pl.Ficha.med = false;

		// ---- 9c) "MORRE" DE NOVO ----
		Vec2 mesa = MesaDoEnma(alem);
		pl.Pos = mesa + new Vec2(320, 0);
		BodyPart cabeca = c.Corpo.Achar("Cabeca")!;
		cabeca.Vida = 0;
		c.SincronizarVida();
		bool morreu = c.Morrer();
		AfirmarAlem("'MORRER' DE NOVO NO OUTRO MUNDO NAO E MORTE (`Death.dm:113-118`, `else if(dead)`): "
					+ "`Morrer` devolve falso e ele continua morto",
					!morreu && pl.Ficha.dead);
		AfirmarAlem("...e sai CURADO (`SpreadHeal(100,1,1)`), de volta na MESA DO ENMA (`loc=locate(187,104,6)`) "
					+ "e em COMA de 2 s (`KO(20)`)",
					cabeca.Vida >= cabeca.VidaMax - 0.01 && Vec2.Distance(pl.Pos, mesa) < 1f
					&& pl.Ficha.KO && c.NocauteRestante > 1.5 && c.NocauteRestante <= Alem.SegundosDeComaDoMortoDeNovo + 0.01,
					$"cabeca {cabeca.Vida:0.##}/{cabeca.VidaMax:0.##} dist {Vec2.Distance(pl.Pos, mesa):0.#} KO={pl.Ficha.KO} resta {c.NocauteRestante:0.##}");
		c.Levantar();

		if (cadaver != null) DesfazerOCadaver(cadaver);
	}

	/// <summary>
	/// UM CORPO DE JOGADOR SEM TELA pras familias 9d e 9e, onde se pedir -- o molde dos `Forjar` das familias 3 e 12. O `Peer` nulo
	/// impede o `Persistir` dele de tocar o disco de verdade. Com fome e vigor de sobra: a cura do fantasma os cobra
	/// (`Regeneracao.TemEnergia`).
	/// </summary>
	private ServerPlayer ForjarCorpoDoAlem(List<ServerPlayer> forjados, int i, string nome, ZoneKey zona, Vec2 onde)
	{
		var novo = new ServerPlayer
		{
			Id = IdBaseDoAlemDeTeste + i,
			Peer = null,
			Name = nome,
			Race = "Human",
			Genero = "Male",
			Idade = 25,
			Zone = zona,
			Pos = onde,
			Conta = $"bancada_alem_{i}",
			Slot = 0,
			Ficha = new Fighter { Race = "Human", BP = 1000 },
			Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		novo.Ficha.Class = "Normal";
		PorNoMundo(novo);
		novo.Ficha.CurrentNutrition = Math.Max(novo.Ficha.CurrentNutrition, 50);
		novo.Ficha.stamina = Math.Max(novo.Ficha.stamina, novo.Ficha.maxstamina * 0.5);
		forjados.Add(novo);
		return novo;
	}

	// =====================================================================
	// 9d. O FANTASMA GRAVADO CAIDO LEVANTA NO LOGIN
	// =====================================================================
	/// <summary>
	/// ============================ O DONO, 2026-10-23 ============================
	/// *"tem um bug q as vezes personagens ficam caidos pra sempre, mesmo 100% bem de vida"* -- *"era player"*. O fantasma cai no
	/// Outro Mundo (a "morte de novo" o cura e o deixa 2 s em coma; o soco de outro morto o poe no coma por nucleo), o save o grava
	/// caido (o salvamento de 2 em 2 minutos, ou o `Drop` de quem sai no chao), e o login de quem esta morto saia do
	/// `PrepararCombate` ANTES de rearmar o nocaute: ele voltava com o `KO` e sem relogio, e nenhum tique o erguia -- nem relogando
	/// de novo. E o vivo que voltava caido so pela bandeira ficava os 225 s do teto; o DM da 10 (`Login.dm:248-250`), e o dono
	/// escolheu os 10.
	///
	/// PELO CAMINHO DE PRODUCAO: a queda (o `Morrer` de um morto, que cai no `MorrerDeNovoNoAlem`; o `Nocautear` por nucleo do
	/// `MeleeResolver`; o nocaute do verb de admin), o disco (o que o `Persistir` grava -- `AccountStore.DeJogador` com a
	/// `FichaSemOsBuffs` -- num `AccountStore` de verdade, e de volta), o login na ordem do `Entrar` (`ParaJogador`, a zona do
	/// save, `PrepararCombate` com o save) e o tique que ergue: o `CombatState.Tick` e a cura (`RegenerarPassivo`), os dois passos
	/// do `TickCombate` pra este corpo. O `TickCombate` inteiro nao serve aqui: ele drenaria os corpos que as familias de cima
	/// deixaram na fila dos mortos (o cidadao da 3), e a 12 conta com eles no lugar. O AVESSO no mesmo disco: o CADAVER (morto
	/// entre os vivos, antes da viagem) volta sem nocaute, so com o relogio da viagem -- mesmo com a cabeca abaixo da linha, que e
	/// o que o nocaute do vivo pegaria.
	/// ==========================================================================
	/// </summary>
	private void OFantasmaGravadoCaidoLevantaNoLogin(List<ServerPlayer> forjados, ZoneKey zonaDosVivos, Vec2 pontoDosVivos)
	{
		GD.Print("[alem] -- 9d) o fantasma gravado caido levanta no login --");
		// O `KO(10, 1)` do `OnLogin` (`Login.dm:249`), LITERAL de proposito: a regua nao le a constante do conserto.
		const double DoDm = 10;
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		Vec2 mesa = MesaDoEnma(alem);
		float t = ZoneCollision.TileSize;
		string pasta = Path.Combine(Path.GetTempPath(), "jandirus_fantasmacaido_" + Guid.NewGuid().ToString("N"));
		var loja = new AccountStore(pasta);
		int proximo = 30;   // ids 91_330 em diante: as familias de cima vao ate o 7, e a 9e comeca no 50

		// O QUE O `Persistir` GRAVA (a ficha sem os buffs), e o corpo SAI do mundo: deslogou.
		void GravarESair(ServerPlayer corpo)
		{
			CharacterSave salvo = AccountStore.DeJogador(corpo, NowMs());
			salvo.Ficha = FichaSemOsBuffs(corpo);
			var conta = new AccountSave { Conta = corpo.Conta };
			conta.Slots[0] = salvo;
			loja.Gravar(conta);
			_players.Remove(corpo.Id);
			ZoneList(corpo.Zone.Hash).Remove(corpo);
		}

		// O LOGIN, na ordem do `Entrar`: o save vira corpo (`ParaJogador` traz a ficha e o ponto), a zona sai do save, e o
		// `PrepararCombate` monta o corpo de luta COM o save. Ele fica fora das listas: so esta familia o tica.
		ServerPlayer? Logar(string conta)
		{
			CharacterSave? volta = loja.Carregar(conta)?.Slots[0];
			if (volta == null) return null;
			var novo = new ServerPlayer { Id = IdBaseDoAlemDeTeste + proximo++, Peer = null, Conta = conta, Slot = 0 };
			AccountStore.ParaJogador(volta, novo);
			novo.Zone = new ZoneKey(volta.ZonaTipo, volta.Zona, volta.ZonaSeed);
			PrepararCombate(novo, volta);
			return novo;
		}

		// QUANTOS SEGUNDOS ATE LEVANTAR, pelos dois passos do `TickCombate` pra este corpo (ver o cabecalho). Nulo = caido no prazo.
		double? AteLevantar(ServerPlayer corpo, double prazo)
		{
			for (double s = Protocol.TickSeconds; s <= prazo + 1e-9; s += Protocol.TickSeconds)
			{
				corpo.Combate.Tick(Protocol.TickSeconds);
				RegenerarPassivo(corpo, Protocol.TickSeconds);
				if (!corpo.Ficha.KO) return s;
			}
			return null;
		}

		// O QUE O `CombatState.Tick` VAI OLHAR, no instante do login.
		bool Armado(ServerPlayer c) => c.Combate.NocauteRestante > 0 || c.Combate.NocautePorVital;
		string Relogio(ServerPlayer c) =>
			$"KO={c.Ficha.KO} resta={c.Combate.NocauteRestante:0.##} s porVital={c.Combate.NocautePorVital} hp={c.Ficha.HP:0.##}";

		try
		{
			// ---- 9d.1) A "MORTE DE NOVO": curado, 2 s de coma -- e o save no meio deles ----
			// (um vivo que morre DENTRO do Outro Mundo fica la, de pe e sem prazo: a primeira linha do `PassoDaMorte`)
			ServerPlayer fantasma = ForjarCorpoDoAlem(forjados, proximo++, "bancada: fantasma que cai", alem, mesa + new Vec2(6 * t, 0));
			fantasma.Combate.Morrer(ignorarSeguro: true);
			PassoDaMorte(fantasma);
			_ = fantasma.Combate.Morrer();   // o morto que "morre" de novo: `AoMorrerDeNovo` -> `MorrerDeNovoNoAlem`
			AfirmarAlem("(montagem) o fantasma caiu pela \"morte de novo\": morto e de pe no Outro Mundo, CAIDO, e com a vida cheia",
						fantasma.Ficha.dead && fantasma.MortoDePe && fantasma.Ficha.KO && fantasma.Ficha.HP >= 99.99, Relogio(fantasma));
			GravarESair(fantasma);
			ServerPlayer? voltou = Logar(fantasma.Conta);
			AfirmarAlem("(montagem) o disco o devolve CAIDO, morto, no Outro Mundo e com a vida cheia (o `KO` mora na ficha, e a ficha vai inteira)",
						voltou is { Ficha: { dead: true, KO: true } } v && Alem.EhOAlem(v.Zone) && v.Ficha.HP >= 99.99,
						voltou == null ? "o disco nao devolveu nada" : $"{voltou.Zone.Name} {Relogio(voltou)}");
			if (voltou == null) return;
			string noLogin = Relogio(voltou);
			bool armado = Armado(voltou);
			double? levantou = AteLevantar(voltou, DoDm + 1);
			AfirmarAlem($"**O FANTASMA GRAVADO CAIDO LEVANTA NO LOGIN**: o login rearma o nocaute dele como o do vivo -- os {DoDm:0} s do `OnLogin` do DM -- e o tique o ergue; antes ele voltava SEM relogio e ficava no chao pra sempre, com a vida cheia (o relato do dono)",
						armado && levantou is { } s && s >= DoDm - 0.5 && s <= DoDm + 0.5 && voltou.Ficha.dead && voltou.MortoDePe,
						$"no login: {noLogin}; levantou em {levantou?.ToString("0.00") ?? "nunca"} s");

			FantasmaCaidoSemRelogioDeTeste = true;
			ServerPlayer? semRelogio;
			try { semRelogio = Logar(fantasma.Conta); }
			finally { FantasmaCaidoSemRelogioDeTeste = false; }
			string semRelogioNoLogin = semRelogio == null ? "" : Relogio(semRelogio);
			bool armadoComODefeito = semRelogio != null && Armado(semRelogio);
			double? levantouComODefeito = semRelogio == null ? 0 : AteLevantar(semRelogio, MeleeResolver.TetoDoNocaute + 1);
			AfirmarAlem("(defeito injetado: o login do morto sai antes do nocaute) o MESMO save volta caido e SEM relogio, e passado o teto do nocaute continua no chao com a vida cheia -- a regua de cima reprova",
						semRelogio != null && !armadoComODefeito && levantouComODefeito == null && semRelogio.Ficha.KO && semRelogio.Ficha.HP >= 99.99,
						$"no login: {semRelogioNoLogin}; levantou em {levantouComODefeito?.ToString("0.00") ?? "nunca"} s");

			// ---- 9d.2) O SOCO DE OUTRO MORTO: o coma por nucleo, com a cabeca abaixo da linha ----
			ServerPlayer socado = ForjarCorpoDoAlem(forjados, proximo++, "bancada: fantasma socado", alem, mesa + new Vec2(8 * t, 0));
			socado.Combate.Morrer(ignorarSeguro: true);
			PassoDaMorte(socado);
			BodyPart cabeca = socado.Combate.Corpo.Achar("Cabeca")!;
			cabeca.Vida = cabeca.VidaMax * 0.199;   // um fio abaixo da linha: a cura de fora de combate a cruza logo depois do piso
			socado.Combate.SincronizarVida();
			socado.Combate.Nocautear(MeleeResolver.TetoDoNocaute, porVital: true);   // o ramo do nocaute do `MeleeResolver`
			GravarESair(socado);
			ServerPlayer? socadoDeVolta = Logar(socado.Conta);
			bool comaNoLogin = socadoDeVolta != null && socadoDeVolta.Ficha.KO && socadoDeVolta.Combate.NocautePorVital;
			string socadoNoLogin = socadoDeVolta == null ? "o disco nao devolveu nada" : Relogio(socadoDeVolta);
			double? levantouSocado = socadoDeVolta == null ? null : AteLevantar(socadoDeVolta, MeleeResolver.TetoDoNocaute);
			AfirmarAlem("...e o fantasma que caiu de um SOCO (a cabeca abaixo da linha) volta no coma por nucleo, e levanta quando a cabeca sara -- pela cura, e nao pelo teto",
						comaNoLogin && levantouSocado is { } ls && ls < MeleeResolver.TetoDoNocaute - 1,
						$"no login: {socadoNoLogin}; levantou em {levantouSocado?.ToString("0.00") ?? "nunca"} s");

			// ---- 9d.3) O VIVO que saiu caido so pela bandeira: o nocaute do verb de admin, cronometrado e com a vida cheia ----
			ServerPlayer vivo = ForjarCorpoDoAlem(forjados, proximo++, "bancada: vivo que sai caido", zonaDosVivos, pontoDosVivos + new Vec2(10 * t, 0));
			Nocautear(vivo);
			AfirmarAlem("(montagem) o vivo esta caido pelo relogio, com a vida cheia",
						vivo.Ficha.KO && !vivo.Ficha.dead && !vivo.Combate.NocautePorVital && vivo.Ficha.HP >= 99.99, Relogio(vivo));
			GravarESair(vivo);
			ServerPlayer? vivoDeVolta = Logar(vivo.Conta);
			string vivoNoLogin = vivoDeVolta == null ? "o disco nao devolveu nada" : Relogio(vivoDeVolta);
			double? levantouVivo = vivoDeVolta == null ? null : AteLevantar(vivoDeVolta, DoDm + 1);
			AfirmarAlem($"**O VIVO QUE VOLTA CAIDO SO PELA BANDEIRA FICA {DoDm:0} S NO CHAO** (o `KO(10, 1)` do `OnLogin`), e nao os 225 s do teto do nocaute",
						levantouVivo is { } lv && lv >= DoDm - 0.5 && lv <= DoDm + 0.5,
						$"no login: {vivoNoLogin}; levantou em {levantouVivo?.ToString("0.00") ?? "nunca"} s");

			NocauteDoLoginNoTetoDeTeste = true;
			ServerPlayer? noTeto;
			try { noTeto = Logar(vivo.Conta); }
			finally { NocauteDoLoginNoTetoDeTeste = false; }
			string noTetoNoLogin = noTeto == null ? "o disco nao devolveu nada" : Relogio(noTeto);
			double? levantouNoTeto = noTeto == null ? 0 : AteLevantar(noTeto, DoDm + 1);
			AfirmarAlem("(defeito injetado: o login no teto do nocaute) o mesmo save continua no chao passados os 10 s, com a vida cheia -- a regua de cima reprova",
						noTeto != null && levantouNoTeto == null && noTeto.Ficha.KO && noTeto.Ficha.HP >= 99.99,
						$"no login: {noTetoNoLogin}; levantou em {levantouNoTeto?.ToString("0.00") ?? "nunca"} s");

			// ---- 9d.4) O AVESSO: o CADAVER que ainda nao viajou, com a cabeca abaixo da linha ----
			ServerPlayer morto = ForjarCorpoDoAlem(forjados, proximo++, "bancada: cadaver gravado", zonaDosVivos, pontoDosVivos + new Vec2(14 * t, 0));
			BodyPart cabecaDoMorto = morto.Combate.Corpo.Achar("Cabeca")!;
			cabecaDoMorto.Vida = cabecaDoMorto.VidaMax * 0.05;
			morto.Combate.SincronizarVida();
			morto.Combate.Morrer(ignorarSeguro: true);
			AfirmarAlem("(montagem) o cadaver: morto entre os vivos, ainda sem viajar, sem nocaute -- e com a cabeca abaixo da linha",
						morto.Ficha.dead && !morto.MortoDePe && !morto.MorteJaViajou && !morto.Ficha.KO && morto.Combate.Corpo.DeveNocautear(),
						Relogio(morto));
			GravarESair(morto);
			ServerPlayer? cadaverDeVolta = Logar(morto.Conta);
			AfirmarAlem("...e o CADAVER gravado volta SEM nocaute: o login dele continua parando no relogio da viagem (com a cabeca abaixo da linha, o nocaute do vivo o pegaria)",
						cadaverDeVolta is { Ficha: { dead: true, KO: false } } cv && !cv.MorteJaViajou && cv.RelogioDaMorte != long.MaxValue,
						cadaverDeVolta == null ? "o disco nao devolveu nada"
							: $"{Relogio(cadaverDeVolta)}; relogio da morte {(cadaverDeVolta.RelogioDaMorte == long.MaxValue ? "trancado" : "armado")}");
		}
		finally
		{
			FantasmaCaidoSemRelogioDeTeste = false;
			NocauteDoLoginNoTetoDeTeste = false;
			try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
			catch (Exception e) { GD.Print($"[alem] nao consegui apagar {pasta}: {e.Message}"); }
		}
	}

	// =====================================================================
	// 9e. A ALMA FORA DO OUTRO MUNDO VOLTA PRA MESA DO ENMA
	// =====================================================================
	/// <summary>
	/// ============================ O DONO, 2026-10-23 ============================
	/// O outro caminho do mesmo relato: o morto que ja viajou e posto entre os vivos sem o passe (o Trazer e o Trazer todos do admin;
	/// e toda porta que move sem perguntar `dead`) ficava la como CADAVER -- deitado, sem andar, sem curar e com o relogio trancado
	/// pelo `IrProAlem` --, com a vida cheia da chegada. O dono escolheu a regra do DM (`Stats.dm:275-292`, *"cannot exist outside
	/// of the Afterlife"*): a alma volta pra mesa do Enma, por qualquer caminho -- e o Trazer e o Trazer todos pulam o morto e
	/// avisam o admin.
	///
	/// O HOST E A ALMA: ele chega aqui como o fantasma de pe que a familia 9 deixou, e sai igual, na mesa do Enma (a 11 conta com
	/// isso). O "qualquer caminho" e o `MoveToZone` cru; a volta, o laco de fichas de producao (`TickFichas`, que passa pelo relogio
	/// do passe). Os avessos: quem tem o passe e o `Keep_Body` ficam entre os vivos, o cadaver que ainda nao viajou fica pro relogio
	/// dele, o passageiro de uma fusao de mortos fica no bolso do selo, o vivo e trazido como sempre, e o admin DENTRO do Outro Mundo
	/// traz o morto.
	/// ==========================================================================
	/// </summary>
	private void AAlmaForaDoOutroMundoVolta(ServerPlayer pl, List<ServerPlayer> forjados, ZoneKey zonaDosVivos, Vec2 pontoDosVivos)
	{
		GD.Print("[alem] -- 9e) a alma fora do Outro Mundo volta pra mesa do Enma --");
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		Vec2 mesa = MesaDoEnma(alem);
		float t = ZoneCollision.TileSize;
		Vec2 entreOsVivos = MapaDaZonaOuCatalogo(zonaDosVivos)?.PontoLivrePerto(pontoDosVivos + new Vec2(12 * t, 0)) ?? pontoDosVivos;
		// O `Ouvir` desliga a escuta ao sair, e esta bancada roda sobre UMA escuta ligada la em cima -- ver a nota da familia 9.
		List<string>? escutaDaBancada = EscutaDeAvisos;

		bool NaMesa() => Alem.EhOAlem(pl.Zone) && Vec2.Distance(pl.Pos, mesa) < 1f;
		bool PresoComoCadaver() =>
			pl.Ficha.dead && !Alem.EhOAlem(pl.Zone) && !pl.MortoDePe && pl.Pose(NowMs(), false) == Protocol.Pose.Nocauteado;
		string Onde() => $"zona={pl.Zone.Name} dePe={pl.MortoDePe} pose={pl.Pose(NowMs(), false)} "
						 + $"relogio={(pl.RelogioDaMorte == long.MaxValue ? "trancado" : $"{pl.RelogioDaMorte - NowMs()} ms")}";

		try
		{
			AfirmarAlem("(montagem) o host e o fantasma de pe do Outro Mundo: morto, ja viajou, sem passe e com o relogio trancado",
						pl.Ficha.dead && pl.MorteJaViajou && pl.MortoDePe && Alem.EhOAlem(pl.Zone) && pl.Ficha.passe_do_enma_ate == 0
						&& pl.RelogioDaMorte == long.MaxValue, Onde());
			pl.Pos = mesa;

			// ---- 9e.1) por QUALQUER caminho: o `MoveToZone` cru, entre os vivos ----
			MoveToZone(pl.Id, zonaDosVivos, entreOsVivos);
			bool preso = PresoComoCadaver() && pl.RelogioDaMorte == long.MaxValue;
			string comoFicou = Onde();
			List<string> noLaco = Ouvir(() => TickFichas());
			EscutaDeAvisos = escutaDaBancada;
			AfirmarAlem("**A ALMA FORA DO OUTRO MUNDO VOLTA**: o morto posto entre os vivos sem o passe (deitado como cadaver, o relogio trancado) e puxado de volta pra mesa do Enma no laco de fichas -- de pe, e avisado (`Stats.dm:275-292`)",
						preso && NaMesa() && pl.MortoDePe && Disse(noLaco, "fora do Outro Mundo"),
						$"entre os vivos: {comoFicou}; depois do laco: {Onde()} | {Ultimos(noLaco)}");

			MoveToZone(pl.Id, zonaDosVivos, entreOsVivos);
			AlmaPerdidaFicaDeTeste = true;
			try { TickFichas(); }
			finally { AlmaPerdidaFicaDeTeste = false; }
			AfirmarAlem("(defeito injetado: a alma perdida fica) o mesmo morto continua entre os vivos depois do laco -- deitado, sem andar e com o relogio trancado: o \"caido pra sempre, com a vida cheia\" do relato",
						PresoComoCadaver() && pl.RelogioDaMorte == long.MaxValue, Onde());
			TickFichas();
			AfirmarAlem("...e desligado o defeito, o mesmo laco o devolve", NaMesa(), Onde());

			// ---- 9e.2) OS AVESSOS: quem fica entre os vivos ----
			pl.Ficha.passe_do_enma_ate = NowMs() + 60_000;
			MoveToZone(pl.Id, zonaDosVivos, entreOsVivos);
			TickFichas();
			AfirmarAlem("...e quem tem o PASSE fica entre os vivos, de pe (o laco nao o puxa)",
						!Alem.EhOAlem(pl.Zone) && pl.MortoDePe, Onde());
			pl.Ficha.passe_do_enma_ate = 1;   // vencido: quem o devolve e o relogio do passe, pela porta dele
			TickFichas();
			AfirmarAlem("(montagem) vencido o passe, ele volta pela porta do passe", NaMesa() && pl.Ficha.passe_do_enma_ate == 0, Onde());

			pl.Ficha.KeepsBody = true;
			MoveToZone(pl.Id, zonaDosVivos, entreOsVivos);
			TickFichas();
			AfirmarAlem("...e o `Keep_Body` tambem fica (o corpo que fica entre os vivos de proposito -- `PassoDaMorte`)",
						!Alem.EhOAlem(pl.Zone) && pl.Ficha.dead, Onde());
			pl.Ficha.KeepsBody = false;
			TickFichas();
			AfirmarAlem("(montagem) sem o `Keep_Body`, o mesmo laco o devolve", NaMesa(), Onde());

			// O CADAVER QUE AINDA NAO VIAJOU: vivo de novo entre os vivos, e morto ali mesmo -- o relogio dos 2 s, sem viagem.
			pl.Combate.Reviver();
			MoveToZone(pl.Id, zonaDosVivos, entreOsVivos);
			pl.Combate.Morrer(ignorarSeguro: true);
			TickFichas();
			AfirmarAlem("...e o CADAVER que ainda nao viajou fica pro relogio dele (o laco nao o arranca antes de o corpo ficar no chao)",
						pl.Ficha.dead && !pl.MorteJaViajou && !Alem.EhOAlem(pl.Zone) && pl.RelogioDaMorte != long.MaxValue, Onde());
			// (desfaz) de volta ao fantasma da mesa sem deixar cadaver: vivo, morto DENTRO do Outro Mundo e trancado la
			pl.Combate.Reviver();
			MoveToZone(pl.Id, alem, mesa);
			pl.Combate.Morrer(ignorarSeguro: true);
			PassoDaMorte(pl);
			AfirmarAlem("(montagem) de volta: o host e o fantasma de pe da mesa do Enma de novo",
						NaMesa() && pl.MortoDePe && pl.MorteJaViajou && pl.RelogioDaMorte == long.MaxValue, Onde());

			// O PASSAGEIRO DE UMA FUSAO: dois mortos fundem no Outro Mundo (o morto de pe funde -- `Fundir`, a porta da danca e dos
			// brincos), e o passageiro vai pro bolso do selo, que nao e lugar de morto. Quem o devolve e a fusao quando acaba.
			ServerPlayer parceiro = ForjarCorpoDoAlem(forjados, 53, "bancada: fantasma que funde", alem, mesa + new Vec2(2 * t, 0));
			parceiro.Combate.Morrer(ignorarSeguro: true);
			PassoDaMorte(parceiro);
			Fundir(parceiro, pl, TipoDeFusao.Potara, estragada: false);
			bool noBolso = EstaFundido(pl.Id) && pl.Zone.Equals(ZonaDoSelo(parceiro.Id)) && !pl.MortoDePe;
			TickFichas();
			AfirmarAlem("...e o PASSAGEIRO de uma fusao de mortos fica no bolso do selo (nao e lugar de morto, mas quem o devolve e a fusao)",
						noBolso && EstaFundido(pl.Id) && pl.Zone.Equals(ZonaDoSelo(parceiro.Id)), Onde());
			if (FusaoDe(pl.Id) is { } fusao) Separar(fusao, "fim da prova");
			AfirmarAlem("(montagem) separados, o host volta pro lado do parceiro, de pe no Outro Mundo",
						!EstaFundido(pl.Id) && Alem.EhOAlem(pl.Zone) && pl.MortoDePe, Onde());
			pl.Pos = mesa;

			// ---- 9e.3) O TRAZER E O TRAZER TODOS PULAM O MORTO, e avisam ----
			ServerPlayer adm = ForjarCorpoDoAlem(forjados, 50, "bancada: admin que traz", zonaDosVivos, entreOsVivos + new Vec2(2 * t, 0));
			List<string> aoTrazer = Ouvir(() => AdminTrazer(adm, pl.Name));
			EscutaDeAvisos = escutaDaBancada;
			AfirmarAlem("**O TRAZER NAO LEVA O MORTO** pra junto dos vivos: ele fica na mesa do Enma, e o admin ouve por que",
						NaMesa() && Disse(aoTrazer, "está morto"), $"{Onde()} | {Ultimos(aoTrazer)}");
			List<string> aoTrazerTodos = Ouvir(() => AdminTrazerTodos(adm));
			EscutaDeAvisos = escutaDaBancada;
			AfirmarAlem("...nem o TRAZER TODOS: o morto fica, e a conta diz quantos ficaram no Outro Mundo",
						NaMesa() && Disse(aoTrazerTodos, "1 morto(s) ficaram no Outro Mundo"), $"{Onde()} | {Ultimos(aoTrazerTodos)}");

			TrazerLevaMortoDeTeste = true;
			try { AdminTrazer(adm, pl.Name); }
			finally { TrazerLevaMortoDeTeste = false; }
			AfirmarAlem("(defeito injetado: o Trazer leva o morto) o mesmo verb arrasta o morto pra junto dos vivos, deitado como cadaver -- a regua de cima reprova",
						PresoComoCadaver(), Onde());
			TickFichas();   // (desfaz) e a alma volta pela regra da 9e.1

			ServerPlayer vivo = ForjarCorpoDoAlem(forjados, 51, "bancada: vivo trazido", alem, mesa + new Vec2(10 * t, 0));
			AdminTrazer(adm, vivo.Name);
			AfirmarAlem("...e o VIVO e trazido como sempre (o crivo e do morto)",
						vivo.Zone.Equals(adm.Zone) && Vec2.Distance(vivo.Pos, adm.Pos) < 1f, $"{vivo.Zone.Name} a {Vec2.Distance(vivo.Pos, adm.Pos):0} px");
			ServerPlayer admDoAlem = ForjarCorpoDoAlem(forjados, 52, "bancada: admin do Outro Mundo", alem, mesa + new Vec2(-6 * t, 0));
			AdminTrazer(admDoAlem, pl.Name);
			AfirmarAlem("...e o admin DENTRO do Outro Mundo traz o morto (la a alma fica de pe)",
						Alem.EhOAlem(pl.Zone) && Vec2.Distance(pl.Pos, admDoAlem.Pos) < 1f && pl.MortoDePe, Onde());
		}
		finally
		{
			EscutaDeAvisos = escutaDaBancada;
			AlmaPerdidaFicaDeTeste = false;
			TrazerLevaMortoDeTeste = false;
			pl.Ficha.KeepsBody = false;
			pl.Ficha.passe_do_enma_ate = 0;
			// O HOST SAI COMO ENTROU: o fantasma de pe da mesa do Enma (a familia 11 o pega daqui).
			if (pl.Ficha.dead && !Alem.EhOAlem(pl.Zone)) MoveToZone(pl.Id, alem, mesa);
			else pl.Pos = mesa;
		}
	}

	// =====================================================================
	// 9f. A FORMA QUE TIRA AS REDEAS FUNCIONA NO FANTASMA
	// =====================================================================
	/// <summary>
	/// ============================ O DONO, 2026-12-08 (pedido 318) ============================
	/// *"quem ta morto nenhuma forma berserk funciona, a pessoa fica parada"*. O fantasma de pe transforma (a 9b''), e a furia lendaria,
	/// o Oozaru selvagem e o Majin insano o possuem como ao vivo -- so o cadaver desarma a posse. Mas o ramo do corpo possuido no
	/// `TicarUmCorpo` saia pelo `dead` cru (nem a IA nem o dono dirigiam: uma estatua), e o `PresaDaFera` pulava todo morto -- no
	/// Outro Mundo, todo mundo. Agora o fantasma possuido anda e caca os corpos de pe; o cadaver continua parando e fora da presa; e a
	/// fera VIVA ve o que via (o pedido e o morto).
	///
	/// PELO CAMINHO DE PRODUCAO: a furia arma e toma o corpo pelo `TickDaFuriaLendaria` (o relogio envelhecido na mao, como na
	/// `--formasteste`), a fera pelo `VirarFera` + `TomarAsRedeas`, e quem dirige e o `TickDosCorposSemDono`. As almas sao corpos
	/// forjados que morrem DENTRO do Outro Mundo (de pe, sem prazo). O palco sem presa e o `PalcoAbertoPraAndar` (o da
	/// `--formasteste`); o com presa, a faixa de chao do `AcharChaoDaVista` (o da `--luaferateste`), longe de todo corpo.
	/// O CADAVER NAO EXISTE NO OUTRO MUNDO (la todo morto fica de pe, `Alem.MortoDePe`): a prova dele e com o fantasma EM VISITA (o
	/// passe do Enma), entre os vivos, ao lado de um corpo que acabou de morrer ali.
	/// O host entra e sai como o fantasma de pe da mesa do Enma (as familias de baixo o pegam daqui); os corpos desta familia (ids
	/// 91_360 em diante) saem do mundo no fim dela.
	/// ==========================================================================
	/// </summary>
	private void AFormaQueTiraAsRedeasNoFantasma(ServerPlayer pl, List<ServerPlayer> forjados, ZoneKey zonaDosVivos)
	{
		GD.Print("[alem] -- 9f) a forma que tira as redeas funciona no fantasma (pedido 318) --");
		const string Furia = "legendary";
		const double Dt = 0.1;
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		Vec2 mesa = MesaDoEnma(alem);
		float t = ZoneCollision.TileSize;
		var daFamilia = new List<ServerPlayer>();
		static long Ms(double s) => (long)(s * 1000);

		// O QUE VOLTA NO FIM (o `finally`): a forma, a maestria da furia, o relogio dela, o tanque e o chao.
		string formaAntes = pl.Forma.Atual;
		double maestriaAntes = pl.Forma.Maestria.De(Furia), kiAntes = pl.Ficha.Ki;
		long furiaAntes = pl.FuriaAte;
		bool koAntes = pl.Ficha.KO;
		double cenaAntes = pl.CenaSegundos;
		var liberadasAntes = new HashSet<int>(pl.Forma.Liberadas);
		var estreiasAntes = new HashSet<int>(pl.Forma.EstreiaVista);

		// UMA ALMA: um corpo forjado que morre DENTRO do Outro Mundo -- de pe e sem prazo (a primeira linha do `PassoDaMorte`).
		ServerPlayer Alma(int i, string nome, Vec2 onde)
		{
			ServerPlayer a = ForjarCorpoDoAlem(forjados, i, nome, alem, onde);
			daFamilia.Add(a);
			a.Combate.Morrer(ignorarSeguro: true);
			PassoDaMorte(a);
			return a;
		}
		bool DePe(ServerPlayer a) => a.Ficha.dead && a.MortoDePe && !a.Ficha.KO && Alem.EhOAlem(a.Zone);
		string Nome(ServerPlayer? o) => o?.Name ?? "ninguem";

		// N TIQUES DO MOTORISTA DE PRODUCAO; diz se o fio contou "andando" em algum deles (a pergunta da `--formasteste`).
		bool Dirigir(int tiques)
		{
			bool andando = false;
			for (int i = 0; i < tiques; i++)
			{
				TickDosCorposSemDono(Dt);
				andando |= EstadoDe(pl, NowMs()).Moving;
			}
			return andando;
		}

		try
		{
			Jandirus.Core.Forms.FormaDef? d = Jandirus.Core.Forms.Catalogo.Def(Furia);
			bool chegou = pl.Ficha.dead && pl.MortoDePe && Alem.EhOAlem(pl.Zone) && !pl.Ficha.KO && pl.Cerebro == null && d != null;
			AfirmarAlem("9f. (montagem) o host chega como o fantasma de pe do Outro Mundo, dono do proprio corpo, e o catalogo tem a forma lendaria",
						chegou, $"morto={pl.Ficha.dead} dePe={pl.MortoDePe} zona={pl.Zone.Name} KO={pl.Ficha.KO} "
								+ $"cerebro={(pl.Cerebro == null ? "nulo" : "outro")} legendary={(d == null ? "nao" : "sim")}");
			if (!chegou || d == null) return;

			// ---- a furia toma o corpo do fantasma, pelo tique dela ----
			// SEM CENA, como na `--formasteste`: a cena desarma a furia e prende o corpo, e o toque no C da 9b'' pode ter deixado uma.
			pl.CenaSegundos = 0;
			pl.Ficha.Ki = pl.Ficha.MaxKi;
			pl.FuriaAte = 0;
			pl.PresaEngajada = 0;
			pl.Forma.Maestria.Por(Furia, 0);
			pl.Forma.Entrar(Furia);
			AplicarForma(pl);
			TickDaFuriaLendaria(pl, Dt);   // arma o relogio do controle
			pl.FuriaAte -= Ms(Jandirus.Core.Forms.FuriaLendaria.SegundosDeControle(d, 0)) + 500;
			TickDaFuriaLendaria(pl, Dt);   // o relogio virou: a furia assume
			bool tomou = pl.CerebroDaPosse != null && SemAsRedeas(pl) && pl.Ficha.dead && pl.MortoDePe;
			AfirmarAlem("9f. (montagem) a furia lendaria TOMA o corpo do fantasma pelo tique dela -- so o cadaver desarma a posse",
						tomou, $"forma={pl.Forma.Atual} posse={(pl.CerebroDaPosse == null ? "nao" : "sim")} morto={pl.Ficha.dead} dePe={pl.MortoDePe}");
			if (!tomou) return;

			// ---- 9f1) SEM PRESA: o palco aberto, e o rumo da fera ----
			Vec2? palco = PalcoAbertoPraAndar(pl, mesa, Dt, tiques: 20);
			AfirmarAlem("9f. (montagem) o Outro Mundo tem um palco aberto pra furia andar, longe de todo corpo",
						palco != null, "nao achei palco: a cena mediria a parede, e nao o passo da IA");
			if (palco is not { } chao) return;
			pl.Pos = chao;
			Vec2 partiu = pl.Pos;
			bool andou = Dirigir(20);
			AfirmarAlem("9f1. **O FANTASMA POSSUIDO PELA FURIA ANDA SOZINHO** (o pedido 318) -- o corpo sai do lugar e o fio diz que ele anda",
						(pl.Pos - partiu).LengthSquared > 1 && andou,
						$"{partiu} -> {pl.Pos}, andando no fio={andou}, plano {pl.Cerebro?.Atual}, presa {pl.PresaEngajada}");

			// ---- 9f2) COM PRESA: uma alma a 4 tiles, na faixa de chao longe de todo corpo ----
			ZoneCollision? mapaDoAlem = MapaDaZonaOuCatalogo(alem);
			(int X, int Y)? faixa = mapaDoAlem == null ? null
				: AcharChaoDaVista(mapaDoAlem, alem, comprimento: 13, colunaDoMuro: -1, longeDe: null);
			AfirmarAlem("9f. (montagem) o Outro Mundo tem uma faixa de 13 celulas de chao longe de todo corpo",
						faixa != null, $"faixa {faixa?.ToString() ?? "nenhuma"}, mapa {(mapaDoAlem == null ? "nenhum" : "ok")}");
			if (mapaDoAlem is not { } mapa || faixa is not { } f0) return;
			Vec2 NaFaixa(int dx) => mapa.CentroDaCelula(f0.X + dx, f0.Y);

			ServerPlayer almaA = Alma(60, "bancada: alma que a furia caca", NaFaixa(4));
			pl.Pos = NaFaixa(0);
			pl.PresaEngajada = 0;
			float longe0 = Vec2.Distance(pl.Pos, almaA.Pos);
			AfirmarAlem("9f. (montagem) a alma esta morta e de pe no Outro Mundo, a 4 tiles do fantasma",
						DePe(almaA) && Math.Abs(longe0 - 4 * t) < 1f,
						$"morta={almaA.Ficha.dead} dePe={almaA.MortoDePe} KO={almaA.Ficha.KO} a {longe0:0} px");
			bool adotou = false;
			float maisPerto = longe0;
			for (int i = 0; i < 10; i++)
			{
				TickDosCorposSemDono(Dt);
				adotou |= pl.PresaEngajada == almaA.Id;
				// a menor distancia, e nao a do fim: o soco pode jogar a alma longe, e a "morte de novo" a leva pra mesa do Enma
				if (almaA.Zone.Equals(pl.Zone)) maisPerto = Math.Min(maisPerto, Vec2.Distance(pl.Pos, almaA.Pos));
			}
			AfirmarAlem("9f2. ...e com uma alma a 4 tiles ele a ADOTA como presa e chega perto dela -- no Outro Mundo todo mundo e morto",
						adotou && maisPerto < longe0 - t, $"presa {pl.PresaEngajada} (a alma e {almaA.Id}), de {longe0:0} px a {maisPerto:0} px");

			// ---- 9f3) A PRESA ENGAJADA FICA: a alma B engajada a 4 tiles, e a C chega a 2 ----
			almaA.Pos = mesa;   // longe da faixa: a conta e so entre a B e a C
			ServerPlayer almaB = Alma(61, "bancada: alma engajada", NaFaixa(4));
			ServerPlayer almaC = Alma(62, "bancada: alma que chega mais perto", NaFaixa(2));
			pl.Pos = NaFaixa(0);
			pl.PresaEngajada = almaB.Id;
			AfirmarAlem("9f. (montagem) as duas almas estao mortas e de pe, a engajada a 4 tiles e a outra mais perto, a 2",
						DePe(almaB) && DePe(almaC) && Vec2.Distance(pl.Pos, almaC.Pos) < Vec2.Distance(pl.Pos, almaB.Pos),
						$"B dePe={DePe(almaB)} C dePe={DePe(almaC)}");
			ServerPlayer? ficou = PresaDaFera(pl, soJogadores: false);
			AfirmarAlem("9f3. ...e com a alma engajada, uma segunda alma que chega mais perto NAO rouba a presa (a furia larga so pela distancia)",
						ficou == almaB, $"{Nome(ficou)} (a engajada e {almaB.Name}, a de perto e {almaC.Name})");

			// ---- 9f4) CAIDO, PARA: o fantasma possuido em KO, de volta ao palco aberto ----
			pl.Pos = chao;
			pl.PresaEngajada = 0;
			pl.Ficha.KO = true;
			Vec2 caiu = pl.Pos;
			bool andouCaido = Dirigir(10);
			pl.Ficha.KO = false;
			AfirmarAlem("9f4. ...e o fantasma possuido que cai em KO PARA -- a guarda do caido continua (o avesso, no mesmo corpo)",
						(pl.Pos - caiu).LengthSquared <= 1 && !andouCaido, $"{caiu} -> {pl.Pos}, andando no fio={andouCaido}");

			// (desfaz) a furia solta o corpo, e a forma volta a de antes
			DevolverAsRedeas(pl);
			pl.FuriaAte = 0;
			pl.Forma.Entrar(formaAntes);
			AplicarForma(pl);

			// ---- 9f5) O OOZARU SELVAGEM DO FANTASMA, no palco aberto (achado de novo: a fera e outro corpo) ----
			VirarFera(pl, Jandirus.Core.Forms.FormaOozaru.Regular);
			TomarAsRedeas(pl);
			// (2026-12-08, o integrador) SEM CENA, como na 9f1: o `VirarFera` arma os 4 s da cena do macaco, que so o `TickDaForma` abate, e
			// em cena o corpo nao anda; no jogo a fera so assume depois dos 6 s de graca, com a cena acabada (a `ce1` reprovou a 9f5 assim)
			pl.CenaSegundos = 0;
			pl.PresaEngajada = 0;
			Vec2? palcoDaFera = PalcoAbertoPraAndar(pl, mesa, Dt, tiques: 20);
			bool fera = pl.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao && pl.CerebroDaPosse != null && pl.Ficha.dead && pl.MortoDePe;
			AfirmarAlem("9f. (montagem) o fantasma virou Oozaru, a fera tomou o corpo dele, e ha um palco aberto pra ela andar",
						fera && palcoDaFera != null, $"oozaru={pl.Oozaru} posse={(pl.CerebroDaPosse == null ? "nao" : "sim")} palco={palcoDaFera != null}");
			if (!fera || palcoDaFera is not { } chaoDaFera) return;
			pl.Pos = chaoDaFera;
			Vec2 partiuAFera = pl.Pos;
			_ = Dirigir(20);
			AfirmarAlem("9f5. **O OOZARU SELVAGEM DO FANTASMA TAMBEM ANDA** -- a fera de pe do Outro Mundo e dirigida como a do vivo",
						(pl.Pos - partiuAFera).LengthSquared > 1, $"{partiuAFera} -> {pl.Pos}, plano {pl.Cerebro?.Atual}");
			DesfazerOozaru(pl, "a bancada desfez a fera.");

			// ---- 9f6) O CADAVER NAO E PRESA: o fantasma em visita (o passe do Enma), entre os vivos ----
			ZoneCollision? mapaDosVivos = MapaDaZonaOuCatalogo(zonaDosVivos);
			(int X, int Y)? faixaViva = mapaDosVivos == null ? null
				: AcharChaoDaVista(mapaDosVivos, zonaDosVivos, comprimento: 13, colunaDoMuro: -1, longeDe: null);
			if (mapaDosVivos is { } mv && faixaViva is { } fv)
			{
				pl.Ficha.passe_do_enma_ate = NowMs() + 60_000;
				MoveToZone(pl.Id, zonaDosVivos, mv.CentroDaCelula(fv.X, fv.Y));
				ServerPlayer cadaver = ForjarCorpoDoAlem(forjados, 63, "bancada: cadaver ao lado da fera morta", zonaDosVivos,
														 mv.CentroDaCelula(fv.X + 2, fv.Y));
				daFamilia.Add(cadaver);
				cadaver.Combate.Morrer(ignorarSeguro: true);
				pl.PresaEngajada = 0;
				AfirmarAlem("9f. (montagem) o fantasma em visita esta de pe entre os vivos, e o corpo a 2 tiles dele e CADAVER",
							pl.EmVisita && pl.MortoDePe && !Alem.EhOAlem(pl.Zone) && EhCadaver(cadaver) && cadaver.Zone.Equals(pl.Zone),
							$"visita={pl.EmVisita} dePe={pl.MortoDePe} zona={pl.Zone.Name} cadaver={EhCadaver(cadaver)}");
				ServerPlayer? viuOCadaver = PresaDaFera(pl, soJogadores: false);
				AfirmarAlem("9f6. (contra-exemplo) a fera MORTA nao adota o CADAVER a 2 tiles -- o morto dos 2 s no chao continua fora da caca",
							viuOCadaver != cadaver, Nome(viuOCadaver));
				pl.Ficha.passe_do_enma_ate = 0;
				MoveToZone(pl.Id, alem, mesa);
			}
			else AfirmarAlem("9f. (montagem) o mundo dos vivos tem uma faixa de 13 celulas de chao longe de todo corpo", false,
							 $"faixa {faixaViva?.ToString() ?? "nenhuma"}, mapa {(mapaDosVivos == null ? "nenhum" : "ok")}");

			// ---- 9f7) O VIVO NAO MUDA: a fera viva no Outro Mundo, e uma alma a 2 tiles dela ----
			ServerPlayer vivo = ForjarCorpoDoAlem(forjados, 64, "bancada: fera viva no Outro Mundo", alem, NaFaixa(8));
			daFamilia.Add(vivo);
			ServerPlayer almaD = Alma(65, "bancada: alma ao lado da fera viva", NaFaixa(10));
			TomarAsRedeasDaFuria(vivo, d, 0);
			vivo.PresaEngajada = 0;
			AfirmarAlem("9f. (montagem) a fera VIVA no Outro Mundo, possuida pela furia, e a alma morta de pe a 2 tiles dela",
						!vivo.Ficha.dead && vivo.CerebroDaPosse != null && DePe(almaD) && Math.Abs(Vec2.Distance(vivo.Pos, almaD.Pos) - 2 * t) < 1f,
						$"viva={!vivo.Ficha.dead} posse={(vivo.CerebroDaPosse == null ? "nao" : "sim")} alma dePe={DePe(almaD)}");
			ServerPlayer? viuAAlma = PresaDaFera(vivo, soJogadores: false);
			AfirmarAlem("9f7. (contra-exemplo) a fera VIVA continua como era -- ela NAO adota a alma morta de pe a 2 tiles (o pedido 318 so muda o morto)",
						viuAAlma == null, Nome(viuAAlma));
		}
		finally
		{
			// O HOST SAI COMO ENTROU: o fantasma de pe da mesa do Enma, dono do proprio corpo, na forma de antes.
			if (pl.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao) DesfazerOozaru(pl, "a bancada desfez a fera.");
			DevolverAsRedeas(pl);
			pl.FuriaAte = furiaAntes;
			pl.PresaEngajada = 0;
			pl.Forma.Maestria.Por(Furia, maestriaAntes);
			pl.Forma.Liberadas.Clear(); pl.Forma.Liberadas.UnionWith(liberadasAntes);
			pl.Forma.EstreiaVista.Clear(); pl.Forma.EstreiaVista.UnionWith(estreiasAntes);
			if (pl.Forma.Atual != formaAntes) pl.Forma.Entrar(formaAntes);
			AplicarForma(pl);
			pl.Ficha.KO = koAntes;
			pl.CenaSegundos = cenaAntes;
			pl.Ficha.Ki = kiAntes;
			pl.Ficha.passe_do_enma_ate = 0;
			pl.Moving = false;
			if (pl.Ficha.dead && !Alem.EhOAlem(pl.Zone)) MoveToZone(pl.Id, alem, mesa);
			else pl.Pos = mesa;
			// OS CORPOS DESTA FAMILIA SAEM DO MUNDO AGORA (as familias de baixo procuram corpos no Outro Mundo e entre os vivos: o
			// `Revive` da segunda metade da 9 pega o morto mais perto); o `finally` da bancada passa por eles de novo, sem efeito.
			foreach (ServerPlayer f in daFamilia)
			{
				DevolverAsRedeas(f);
				_npcsPraTirar.Remove(f);
				_players.Remove(f.Id);
				ZoneList(f.Zone.Hash).Remove(f);
			}
		}
	}

	// =====================================================================
	// 10. AS PAREDES DO OUTRO MUNDO NAO CAEM
	// =====================================================================
	/// <summary>
	/// A barreira do Enma e parede, e parede cai na porrada em todo o resto do jogo. O dono viu a
	/// consequencia: *"nao deixe players destruirem paredes no outro mundo, pq com isso eles conseguem
	/// burlar a barreira do enma"*. A recusa mora no unico ponto por onde uma celula cai
	/// (`DerrubarCelula`) e e por ZONA; o avesso e a MESMA funcao derrubando uma parede da Terra.
	/// </summary>
	private void AsParedesDoOutroMundoNaoCaem()
	{
		GD.Print("[alem] -- 10) as paredes do Outro Mundo nao caem (a barreira do Enma) --");
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(alem);
		AfirmarAlem("(montagem) o mapa do Outro Mundo esta carregado", mapa != null);
		if (mapa == null) return;

		(int ex, int ey) = CelulaDoPonto(MesaDoEnma(alem));
		(int cx, int cy) = (-1, -1);
		for (int r = 1; r < 80 && cx < 0; r++)
			for (int dy = -r; dy <= r && cx < 0; dy++)
				for (int dx = -r; dx <= r && cx < 0; dx++)
					if (mapa.BlockedCell(ex + dx, ey + dy) && !mapa.NaBorda(ex + dx, ey + dy)
						&& !mapa.Indestrutivel(ex + dx, ey + dy))
						(cx, cy) = (ex + dx, ey + dy);
		AfirmarAlem("(montagem) ha uma parede quebravel-em-tese perto da mesa do Enma", cx >= 0, $"({cx},{cy})");
		if (cx < 0) return;

		bool caiu = DerrubarCelula(alem, cx, cy);
		bool anotada = _cenarioCaido.TryGetValue(ChaveDeEstado(alem), out HashSet<(int X, int Y)>? h) && h.Contains((cx, cy));
		AfirmarAlem("NO OUTRO MUNDO A PAREDE NAO CAI: `DerrubarCelula` recusa pela ZONA (arremesso, raio e terremoto "
					+ "passam por ela) -- a barreira do Enma fica de pe",
					!caiu && mapa.BlockedCell(cx, cy) && !anotada, $"caiu={caiu} bloqueada={mapa.BlockedCell(cx, cy)} anotada={anotada}");

		// O AVESSO: a mesma funcao, numa parede da Terra, derruba -- e a bancada devolve a parede.
		ZoneKey terra = ZoneKey.Premade("Earth");
		ZoneCollision? mapaT = MapaDaZonaOuCatalogo(terra);
		(int tx, int ty) = (-1, -1);
		if (mapaT != null)
			for (int y = 8; y < mapaT.Height - 8 && tx < 0; y++)
				for (int x = 8; x < mapaT.Width - 8 && tx < 0; x++)
					if (mapaT.BlockedCell(x, y) && !mapaT.NaBorda(x, y) && !mapaT.Indestrutivel(x, y)
						&& !(_cenarioCaido.TryGetValue(ChaveDeEstado(terra), out HashSet<(int X, int Y)>? hc) && hc.Contains((x, y))))
						(tx, ty) = (x, y);
		bool caiuNaTerra = tx >= 0 && DerrubarCelula(terra, tx, ty);
		AfirmarAlem("...e a MESMA funcao, numa parede da Terra, derruba: a recusa e do LUGAR, nao um `return false` geral",
					caiuNaTerra, $"({tx},{ty})");
		if (caiuNaTerra)
		{
			mapaT!.Fechar(tx, ty);
			_cenarioCaido[ChaveDeEstado(terra)].Remove((tx, ty));
		}

		// (2026-10-16) O CEU E O INFERNO QUEBRAM -- o dono: *"blz outro mundo pode deixar indestrutivel, mas hell e heaven pode deixar
		// destruir"*. A recusa e SO do Outro Mundo; numa parede quebravel de cada um a mesma funcao derruba (e a bancada devolve).
		foreach (string nome in new[] { Alem.ZonaDoCeu, Alem.ZonaDoInferno })
		{
			ZoneKey z = ZoneKey.Premade(nome);
			ZoneCollision? m = MapaDaZonaOuCatalogo(z);
			(int qx, int qy) = (-1, -1);
			if (m != null)
				for (int y = 8; y < m.Height - 8 && qx < 0; y++)
					for (int x = 8; x < m.Width - 8 && qx < 0; x++)
						if (m.BlockedCell(x, y) && !m.NaBorda(x, y) && !m.Indestrutivel(x, y)
							&& !(_cenarioCaido.TryGetValue(ChaveDeEstado(z), out HashSet<(int X, int Y)>? hz) && hz.Contains((x, y))))
							(qx, qy) = (x, y);
			bool caiu2 = qx >= 0 && DerrubarCelula(z, qx, qy);
			AfirmarAlem($"...e no {nome} a parede CAI: so o Outro Mundo e indestrutivel", caiu2, $"({qx},{qy})");
			if (caiu2)
			{
				m!.Fechar(qx, qy);
				_cenarioCaido[ChaveDeEstado(z)].Remove((qx, qy));
			}
		}
	}

	// =====================================================================
	// 11. AS PORTAS DO OUTRO MUNDO E A ALMA
	// =====================================================================
	/// <summary>
	/// O dono (2026-09-04): *"se voce tiver uma alma neutra ou boa (karma alto) voce deveria estar liberado
	/// pra abrir as portas do outro mundo e ir pro caminho da serpente, e isso nao ta acontecendo"*. Duas
	/// causas: o tique das portas pulava TODO morto (`pl.Ficha.dead`), e nao havia barreira pela alma. Aqui:
	/// o fantasma neutro abre; o coracao negro e quem cumpre pena batem na barreira espiritual.
	/// </summary>
	/// <summary>
	/// (2026-10-26) 11b) O MURO DO OUTRO MUNDO BARRA QUEM VOA -- o dono: *"Ta dando pra voar por cima das paredes do outro mundo, assim dando
	/// pra burlar quando vc tem karma negativo"*. A porta de cima do patio do Enma e a barreira (a familia 11); aqui, o muro ao lado dela,
	/// pelo funil do movimento: a caixa de um corpo no ar, acima do cenario (`Voo.ModoNaAltura`), em cima do muro, e o passo que o
	/// servidor valida (`MoveRules.ValidateStep`) de dentro do patio pra fora, por cima dele. O controle: o mesmo voo, numa parede da Terra
	/// que nao e de predio, passa. O contra-exemplo: `Alem.MuroDeixaVoarDeTeste`.
	/// </summary>
	private void OMuroDoOutroMundoBarraQuemVoa()
	{
		GD.Print("[alem] -- 11b) o muro do Outro Mundo barra quem voa (a barreira das portas nao se pula pelo ceu) --");
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(alem);
		if (mapa == null || !_portasDoMapa.TryGetValue(alem.Name, out List<PortaDoMapa>? portas) || portas.Count == 0)
		{ AfirmarAlem("(montagem) o mapa do Outro Mundo e as portas dele estao carregados", false); return; }
		const int T = ZoneCollision.TileSize;
		ModoDeTravessia noAlto = Voo.ModoNaAltura(Voo.AlturaQueAtravessa + T, ModoDeTravessia.Voando);

		// O MURO: a porta mais perto da mesa do Enma, e a celula do muro a quatro celulas dela na mesma fileira (parede, e nao porta).
		(int ex, int ey) = CelulaDoPonto(MesaDoEnma(alem));
		PortaDoMapa porta = portas.OrderBy(p => Math.Abs(p.X - ex) + Math.Abs(p.Y - ey)).First();
		int mx = porta.X - 4, my = porta.Y;
		bool ehMuro = mapa.BlockedCell(mx, my) && !portas.Any(p => p.X == mx && p.Y == my);
		Vec2 emCima = new(mx * T + T / 2f, my * T + T / 2f - MoveRules.FeetOffsetY);
		// o passo: do chao livre ao sul do muro pra dois tiles ao norte dele, de uma vez (um passo valido no tempo, com o orcamento cheio)
		int sul = my + 1;
		while (sul < my + 6 && mapa.BlockedCell(mx, sul)) sul++;
		Vec2 de = new(mx * T + T / 2f, (sul + 1) * T + T / 2f - MoveRules.FeetOffsetY), pra = new(de.X, de.Y - 4 * T);

		bool PassaPorCima(ZoneCollision m, Vec2 c, Vec2 a, Vec2 b, out bool cabeEmCima)
		{
			cabeEmCima = !MoveRules.Occupied(m, c, noAlto);
			float orcamento = 1e6f;
			bool aceito = MoveRules.ValidateStep(a, b, 1f, 1000f, m, ref orcamento, out Vec2 ficou, false, noAlto);
			return aceito && Math.Abs(ficou.Y - b.Y) < 1;
		}
		bool passou = PassaPorCima(mapa, emCima, de, pra, out bool cabe);
		AfirmarAlem("**O MURO DO OUTRO MUNDO BARRA QUEM VOA** (o dono, 2026-10-26: *\"da pra voar por cima das paredes do outro mundo\"*): no ar, acima do cenario, o corpo nao cabe em cima do muro do patio do Enma, e o passo de dentro do patio pra fora, por cima dele, e recusado",
					ehMuro && !cabe && !passou, $"muro ({mx},{my}) parede={ehMuro}; cabe em cima={cabe}; passo aceito={passou}");

		Alem.MuroDeixaVoarDeTeste = true;
		bool passouComODefeito;
		try { passouComODefeito = PassaPorCima(mapa, emCima, de, pra, out _); }
		finally { Alem.MuroDeixaVoarDeTeste = false; }
		AfirmarAlem("   DEFEITO INJETADO (o voo alto por cima do muro, o jogo de antes): o mesmo passo passa por cima -- a regua de cima REPROVA",
					passouComODefeito, $"passou={passouComODefeito}");

		// O CONTROLE: na Terra, uma parede que nao e de predio, com chao livre ao sul e ao norte -- o mesmo voo passa por cima.
		ZoneCollision? terra = MapaDaZonaOuCatalogo(ZoneKey.Premade("Earth"));
		bool passaNaTerra = false;
		string ondeNaTerra = "nenhuma";
		if (terra != null)
			for (int y = 20; y < terra.Height - 20 && ondeNaTerra == "nenhuma"; y++)
				for (int x = 20; x < terra.Width - 20 && ondeNaTerra == "nenhuma"; x++)
				{
					if (!terra.BlockedCell(x, y) || terra.Bloqueia(x, y, noAlto)) continue;
					bool livre(int dy) => !terra.BlockedCell(x - 1, y + dy) && !terra.BlockedCell(x, y + dy) && !terra.BlockedCell(x + 1, y + dy)
										  && !terra.EhAgua(x, y + dy) && !terra.Bloqueia(x, y + dy, noAlto);
					if (!livre(2) || !livre(3) || !livre(-2) || !livre(-3)) continue;
					ondeNaTerra = $"({x},{y})";
					Vec2 c = new(x * T + T / 2f, y * T + T / 2f - MoveRules.FeetOffsetY);
					passaNaTerra = PassaPorCima(terra, c, new Vec2(c.X, c.Y + 2 * T), new Vec2(c.X, c.Y - 2 * T), out _);
				}
		AfirmarAlem("...e o MESMO voo, numa parede da Terra que nao e de predio, passa por cima: a regra e do mapa do Outro Mundo",
					passaNaTerra, $"parede {ondeNaTerra}; passou={passaNaTerra}");
	}

	private void AsPortasDoOutroMundoEAAlma(ServerPlayer pl)
	{
		GD.Print("[alem] -- 11) as portas do Outro Mundo e a alma --");
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		if (!_portasDoMapa.TryGetValue(alem.Name, out List<PortaDoMapa>? portas) || portas.Count == 0)
		{ AfirmarAlem("(montagem) o mapa do Outro Mundo tem portas", false, "nenhuma"); return; }
		PortaDoMapa porta = portas[0];
		const int T = ZoneCollision.TileSize;

		int karmaAntes = pl.Karma;
		long penaAntes = pl.Ficha.hell_lockout_until;
		bool mortoAntes = pl.Ficha.dead, viajouAntes = pl.MorteJaViajou;
		long relogioAntes = pl.RelogioDaMorte;
		ZoneKey zonaAntes = pl.Zone;
		Vec2 posAntes = pl.Pos;
		bool movingAntes = pl.Moving;
		Facing facingAntes = pl.Facing;
		try
		{
			// morto de pe, um tile ao SUL da porta, olhando pra ela, andando
			pl.Ficha.dead = true; pl.MorteJaViajou = true; pl.RelogioDaMorte = long.MaxValue;
			MoveToZone(pl.Id, alem, new Vec2(porta.X * T + T / 2f, (porta.Y + 1) * T + T / 2f - MoveRules.FeetOffsetY));
			pl.Facing = Facing.North;
			pl.Moving = true;
			bool Aberta() => _portasAbertas.TryGetValue(ChaveDeEstado(alem), out Dictionary<(int X, int Y), long>? a) && a.ContainsKey((porta.X, porta.Y));
			void Fechar() { if (_portasAbertas.TryGetValue(ChaveDeEstado(alem), out Dictionary<(int X, int Y), long>? a)) a.Remove((porta.X, porta.Y)); }

			Fechar();
			pl.Karma = Karma.Neutro; pl.Ficha.hell_lockout_until = 0;
			TickDasPortas();
			AfirmarAlem("ALMA NEUTRA, morta e de pe: a porta do Outro Mundo ABRE pra ela (o tique nao pula mais o morto de pe)",
						Aberta(), $"porta ({porta.X},{porta.Y}) aberta={Aberta()}");

			Fechar();
			pl.Karma = 40;
			TickDasPortas();
			AfirmarAlem("...e ALMA BOA (karma 40) tambem", Aberta());

			Fechar();
			pl.Karma = -5; pl.AvisoDaBarreiraAte = 0;
			EscutaDeAvisos?.Clear();
			TickDasPortas();
			AfirmarAlem("CORACAO NEGRO (karma -5): a barreira espiritual sela a porta -- e o aviso manda falar com o Enma",
						!Aberta() && (EscutaDeAvisos?.Any(a => a.Contains("barreira espiritual", StringComparison.Ordinal)) == true),
						$"aberta={Aberta()} avisos={EscutaDeAvisos?.Count}");

			Fechar();
			pl.Karma = Karma.Neutro; pl.Ficha.hell_lockout_until = NowMs() + 60_000; pl.AvisoDaBarreiraAte = 0;
			TickDasPortas();
			AfirmarAlem("...e quem ainda CUMPRE PENA tambem nao abre, mesmo com o karma ja limpo", !Aberta());
			Fechar();

			pl.Ficha.hell_lockout_until = 0;
			pl.Ficha.dead = false;
			TickDasPortas();
			AfirmarAlem("...enquanto um VIVO (o admin que foi la) abre sem ser perguntado pela alma", Aberta());
			Fechar();
		}
		finally
		{
			pl.Karma = karmaAntes;
			pl.Ficha.hell_lockout_until = penaAntes;
			pl.Ficha.dead = mortoAntes;
			pl.MorteJaViajou = viajouAntes;
			pl.RelogioDaMorte = relogioAntes;
			pl.Moving = movingAntes;
			pl.Facing = facingAntes;
			if (!pl.Zone.Equals(zonaAntes)) MoveToZone(pl.Id, zonaAntes, posAntes); else pl.Pos = posAntes;
		}
	}
}
