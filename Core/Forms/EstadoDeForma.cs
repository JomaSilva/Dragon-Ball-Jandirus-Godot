namespace Jandirus.Core.Forms;

/// <summary>Por que a transformacao nao rolou. <see cref="Pode"/> = rolou.</summary>
public enum RecusaForma
{
	Pode = 0,

	// ============================ `NaoEhSaiyajin` FOI DELETADA, E ELA ERA UMA CONFISSAO ============================
	// Ela morava aqui desde o primeiro dia, com o nome exato da regra que faltava, e **nunca teve uma
	// unica referencia** -- porque a regra nao existia: o `Catalogo.LinhasAbertas` entregava a escada
	// Saiyajin a qualquer raca que nao fosse Primal, Legendary, Futuro ou Frost Demon. Um Namekuseijin
	// com BP suficiente apertava C e virava Super Saiyajin.
	//
	// A porta foi fechada por raca nesta sessao (ver `LinhasAbertas`) e quem responde por ela e a
	// `LinhaFechada`, que ja era a recusa das outras exclusoes de linha -- e e a recusa CERTA: o
	// `PorQueNao` a filtra da mensagem de proposito ("aquela escada nao e desta pessoa"), e dizer a um
	// Humano que ele "nao e Saiyajin" ensinaria que existe um jeito de ser.
	//
	// Foi deletada em vez de ficar como sinonimo porque a regra da casa e essa (codigo substituido se
	// DELETA), e porque um valor de enum com o nome de uma regra e o jeito mais silencioso que este
	// projeto ja achou de PARECER ter a regra. `RecusaForma` nao vai pra rede nem pra save -- o unico
	// portador dela e o `Capacidades.RecusaDaForma`, em memoria --, entao renumerar nao quebra nada.
	// =========================================================================================================
	SemPoder,        // BP base insuficiente
	SemMaestria,     // grade/degrau que ainda nao abriu
	ForaDeOrdem,     // tentou pular degrau
	SemKi,
	Caido,
	JaEsta,
	LinhaFechada,    // a linha nao e deste personagem (Primal, Futuro, divinas...)
	SemLinhagem,
	SemClasse,
	SemFormaAnterior, // pede uma forma de OUTRA linha (SSJ4 <- Oozaru Dourado)
	NaoConcedida,     // so por concessao, e ninguem concedeu (o Mistico, pelo ritual do Kaioshin)
	SemGodKi,
	SemEnergia,
	FormaErrada,      // pede estar noutra forma AGORA (Blue = SSJ + ki divino)
	SemFuria,         // o despertar pede RAIVA e a que este corpo tem nao chega la (ver NivelDeRaiva)
	SemPoderPraRaivaComum,   // a raiva COMUM abre esta forma, mas cobra mais BP do que ele tem (FormaDef.AgioNaRaivaComum)
	SemHabilidade,    // a forma se COMPRA antes de se ter (ver FormaDef.PedeFlag)
	SemPoderPraIrritado, // o IRRITADO abre a forma, mas cobra a porta x PortaDoIrritado (2,5)
}

/// <summary>
/// A FORMA EM QUE O PERSONAGEM ESTA, e o que ele domina de cada uma.
///
/// Vive no Core porque as duas pontas precisam da MESMA resposta: o cliente pra desenhar a aba
/// Formas (e nao oferecer o que vai ser recusado) e o servidor pra decidir. O que o cliente NAO
/// faz e aplicar o multiplicador -- isso e poder, e poder so o servidor calcula.
/// </summary>
public sealed class EstadoDeForma
{
	/// <summary>
	/// OS LIMIARES DESTE PERSONAGEM. Nulo = usa a constante de fabrica.
	///
	/// Vive aqui e nao no <see cref="Jandirus.Core.Stats.Fighter"/> porque e dado de FORMA, nao de
	/// corpo -- quem pergunta "posso virar?" ja tem este objeto na mao.
	/// </summary>
	public LimiaresPessoais? Limiares;

	/// <summary>Id da forma atual. <see cref="Catalogo.IdBase"/> = normal.</summary>
	public string Atual = Catalogo.IdBase;

	public Maestrias Maestria = new();

	// ============================ UM CONJUNTO ERA DUAS COISAS ============================
	// Ate aqui existia UM `JaDespertou` respondendo a duas perguntas diferentes:
	//
	//   * "esta forma esta LIBERADA?"  -- o que os gates leem (`PedeFormaDespertada`);
	//   * "a ESTREIA dela ja tocou?"   -- o que decide se a cinematica roda.
	//
	// Enquanto o unico jeito de liberar uma forma era ENTRAR nela, as duas respostas eram a mesma
	// e nada quebrava. O Oozaru Dourado dominado quebra: sair dele **poe o corpo em SSJ4 sem cena**
	// (pedido do dono: "apenas o ozaru e desfeito e o player cai no estagio de ssj4"), e a cena do
	// SSJ4 tem que tocar depois, na primeira vez que ele SUBIR ate la apertando o C. Com um
	// conjunto so, liberar consumiria a estreia e o jogador perderia a cinematica **em silencio**
	// -- o pior tipo de defeito, porque nada na tela diz que faltou alguma coisa.
	//
	// O nome mudou junto (`JaDespertou` -> `Liberadas`) de proposito: e o compilador achando os
	// consumidores por mim. Quem so quer o gate le `Liberadas`; quem quer a cena le `EstreiaVista`.
	// ==================================================================================

	/// <summary>
	/// Formas que este personagem tem LIBERADAS. Guardado pelo <see cref="FormaDef.IdRede"/> -- o
	/// mesmo inteiro de sempre, pra o save antigo carregar sem conversao.
	///
	/// Libera-se ENTRANDO na forma (o caminho normal) ou por conquista de outra linha (o Oozaru
	/// Dourado dominado libera o SSJ4). Ver <see cref="Liberar"/>.
	/// </summary>
	public HashSet<int> Liberadas = [];

	/// <summary>
	/// Formas cuja ESTREIA ja foi assistida. Subconjunto de <see cref="Liberadas"/> na pratica --
	/// nao da pra ver a cena de uma forma sem estar nela, e estar nela libera.
	///
	/// Persiste junto com as liberadas: a cinematica roda uma vez POR PERSONAGEM, nao por sessao.
	/// </summary>
	public HashSet<int> EstreiaVista = [];

	/// <summary>
	/// AS PORTAS QUE UM MESTRE JA CORTOU PELA METADE, pelo <see cref="FormaDef.IdRede"/>.
	///
	/// ============================ O DM CORTA O LIMIAR; AQUI SE ANOTA O CORTE ============================
	/// No original a transformacao assistida e PERMANENTE por um efeito colateral: as procs
	/// canonicas fazem `ssjat /= 2` na primeira vez (`SSj()`: *"if(!hasssj) ssjat/=2"*), e o
	/// `mst_form_seal` (`MasterStudent.dm:376`) completa o que elas esquecem (`ssj3at *= 0.5`,
	/// `ssjat *= 0.5` do lssj1). Ou seja: la o numero sorteado no nascimento e REESCRITO.
	///
	/// Aqui ele nao pode ser: o <see cref="LimiaresPessoais"/> e sorteado uma vez e a promessa
	/// dele -- "isto rola uma vez e nunca mais" -- e o que faz o SSJ de cada um custar diferente.
	/// Entao o que se guarda e o FATO ("um mestre abriu esta porta pra mim"), e o
	/// <see cref="Avaliar"/> aplica o corte toda vez que ela for consultada.
	///
	/// **E ISTO NAO E DETALHE DE GOSTO, E O CONSERTO DE UM BUG CONHECIDO DO DM.** O proprio
	/// `mst_form_apply` (`:358-360`) explica por que nao seta as flags de posse antes de chamar a
	/// proc canonica: cravar `hasssj` pulava o corte e o aluno ficava *"com uma forma na qual nao
	/// conseguia reentrar"*. Aqui aconteceria o mesmo se o corte valesse so na tentativa: o passo 8
	/// cobra a porta SEMPRE (inclusive de forma ja liberada), entao o aluno despertaria com o
	/// mestre, voltaria pra base e nao subiria mais ate dobrar o BP.
	/// ================================================================================================
	/// </summary>
	public HashSet<int> PortasCortadas = [];

	/// <summary>
	/// ANOTA QUE UM MESTRE ABRIU ESTA PORTA. Devolve TRUE se foi esta chamada que a abriu.
	/// Chamado uma vez, no sucesso da transformacao assistida (`GameServer.Mestre.cs`).
	/// </summary>
	public bool CortarPorta(string id) => PortasCortadas.Add(Catalogo.Rede(id));

	/// <summary>
	/// ============================ A PORTA DE BP DESTA FORMA **PRA ESTE PERSONAGEM** ============================
	/// O limiar PESSOAL (sorteado no nascimento, <see cref="LimiaresPessoais"/>) com o corte de mestre
	/// ja aplicado. Zero = a forma nao tem porta de BP.
	///
	/// **ELE ERA UM BLOCO DENTRO DO <see cref="Avaliar"/>, e virou metodo porque ganhou um segundo
	/// leitor**: o despertar do Super Namekuseijin pelo proprio poder
	/// (`GameServer.ConferirODespertarDoSuperNamekuseijin`, o pedido N5 do dono) precisa fazer
	/// exatamente esta pergunta fora de uma tentativa de transformacao. Reescrever as tres linhas la
	/// seria a copia que envelhece calada -- a que nao saberia do corte de mestre, ou nao saberia do
	/// limiar pessoal, ou nao saberia da regra do "menor corte manda" logo abaixo.
	///
	/// A PORTA E DESTE PERSONAGEM: no original cada um sorteia o proprio limiar ao nascer
	/// (`statsaiyan.dm:50-56`), e por isso um Saiyajin vira SSJ antes do irmao com o mesmo poder. Sem
	/// <see cref="Limiares"/> (save antigo, NPC) vale a constante do catalogo -- o mesmo numero de antes.
	/// ======================================================================================================
	/// </summary>
	/// <param name="fatorDaPorta">
	/// O corte que um mestre esta oferecendo AGORA. 1 = ninguem cortando. Ver o `Math.Min` la dentro.
	/// </param>
	public double PortaDeBp(FormaDef d, double fatorDaPorta = 1)
	{
		if (d.PortaBp <= 0) return 0;

		double porta = Limiares?.Porta(d) is > 0 and var p ? p : d.PortaBp;

		// O MENOR CORTE MANDA, e nunca os dois. `fatorDaPorta` e a TENTATIVA de agora (o mestre
		// esta ali, provocando) e `PortasCortadas` e o corte que UM mestre ja fez um dia -- as
		// duas metades sao a MESMA metade, e multiplica-las daria um quarto da porta pra quem
		// desperta assistido duas vezes. Ver `PortasCortadas` pra por que o corte persiste.
		double fator = Math.Min(fatorDaPorta,
			PortasCortadas.Contains(d.IdRede) ? Jandirus.Core.Skills.Discipulado.FatorAssistido : 1);
		return porta * fator;
	}

	/// <summary>
	/// HA QUANTO TEMPO EM COMBATE CONTINUO, em segundos. E o `combatTime` do DM.
	///
	/// Mora aqui e nao no combate porque so as formas o consomem: a rampa do Legendary e o bonus do
	/// Legendary Primal. Quem zera e a tag de combate expirando.
	/// </summary>
	public double CombateSegundos;

	/// <summary>
	/// (2026-10-16) HA QUANTO TEMPO ESTE CORPO ESTA NUMA FORMA QUE SOBE COM A LOUCURA, em segundos -- a Forma Pura insana do
	/// Corrupted Majin (`FormaDef.SobeNaLoucura`). Irmao do <see cref="CombateSegundos"/> e pelo mesmo motivo de morar aqui: so a
	/// forma o consome. Quem o anda e quem o zera e a saga (`GameServer.SagaDoMajin.cs`); fora da insana ele vale zero.
	/// </summary>
	public double LoucuraSegundos;

	/// <summary>
	/// A TECLA C PASSA PELOS GRADES DO SSJ1? E preferencia do JOGADOR -- o verb `graus` (aba Other,
	/// ver `GameServer.Formas.cs`) e o pedido do dono: *"com eles LIGADOS, no ssj1 (masterizado ou
	/// nao) apertar C duas vezes passa pelos grades antes do ssj2; DESLIGADOS, pula direto pro
	/// ssj2"*.
	///
	/// ============================ SAO TRES ESTADOS, E O NULO NAO E PREGUICA ============================
	/// `null` = **ninguem opinou**, e e o que todo corpo SEM DONO carrega: o NPC sorteado
	/// (`SorteioDeNpc.AbrirFormas`) e o cerebro da IA (`GameServer.Ia.cs`) sobem a escada por este
	/// mesmo <see cref="Proxima"/>, e nenhum dos dois tem um jogador pra apertar botao. Com nulo eles
	/// ficam com a regra de sempre -- o degrau MAIS FORTE alcancavel --, que e o que faziam ontem.
	///
	/// **E OS DOIS OUTROS VALORES MEXERIAM NO NPC, cada um pro seu lado.** Com `true`, um NPC de
	/// maestria 100 (ha dois no `npcs.json`) desceria de 6x (SSJ1 dominado) pra 3x (Grade 2) NO MEIO
	/// DA LUTA, porque a preferencia poe o ramo na frente do tronco. Com `false`, ele nunca abriria
	/// os grades na biografia -- e o SSJ2 dele sairia mais fraco, porque o piso do SSJ2 conta o
	/// MAIOR RAMO ABERTO (`Catalogo.MaiorRamoAberto`): apagar o Grade 3 da escada apaga 2x do degrau
	/// seguinte. Um booleano nao tem onde por "corpo sem dono".
	/// ================================================================================================
	///
	/// Quem preenche pro jogador e o login (`GameServer.RestaurarFormaEDisciplina`), com `true`
	/// quando o disco nao diz nada: LIGADO e o lado que o jogo ja tinha.
	/// </summary>
	public bool? GradesLigados;

	/// <summary>
	/// (2026-10-23) O C DUPLO VAI PRIMEIRO PELAS FORMAS DIVINAS, OU PELAS MORTAIS? E preferencia do JOGADOR -- o verb `divinas_c`
	/// (aba Other, ver `GameServer.Formas.cs`) e o pedido do dono: *"atualmente quem libera god ki nao consegue virar as formas
	/// mortais, so as divinas [...] ou tendo um botao q troca entre o c duas vezes virar as formas mortais e o c duas vezes virar forma
	/// divina"* (a decisao dele: "as duas" -- o botao gravado no personagem, e a forma divina na tecla indo direto).
	///
	/// ============================ POR QUE O GOD KI TRANCAVA AS MORTAIS ============================
	/// Ninguem escreveu essa regra: ela saia do <see cref="Proxima"/>, que devolve o degrau MAIS FORTE alcancavel. Quem desperta o ki
	/// divino tem o Super Saiyajin God (22x) a um toque da base, e ele ganha do SSJ1 (2x/6x), do SSJ2 (ate 10x) e do SSJ3 (16x): o C da
	/// base caia SEMPRE no SSG, e do SSG so sobrava o Blue. O jogador perdia as formas mortais pelo C sem nada na tela dizer por que.
	/// ===============================================================================================
	///
	/// ============================ E ORDEM, NAO FILTRO -- A OUTRA FAMILIA FICA DE RESERVA ============================
	/// `true` = as DIVINAS primeiro (`DespertarDivino.EhFormaDivina`: as que pedem ki divino); `false` = as MORTAIS primeiro. Quando a
	/// familia escolhida nao tem degrau acima de onde o corpo esta, o C sobe pela outra -- e isso nao e enfeite: um filtro duro ENCALHA
	/// linhas que cruzam as duas familias. O Prodigial sobe pelo Mistico (mortal) pra chegar no Beast (divino); o Primal sai do Full Power
	/// (mortal) pro Limit Breaker (divino). Com filtro, o C pararia no meio dessas escadas ate o jogador trocar o botao.
	/// =============================================================================================================
	///
	/// `null` = **corpo sem dono** (o NPC sorteado, o cerebro da IA): a regra de sempre, o mais forte de todos numa passada so -- pelo
	/// mesmo argumento do <see cref="GradesLigados"/>, que e o molde deste campo. Quem preenche pro jogador e o login
	/// (`GameServer.RestaurarFormaEDisciplina`), com <see cref="CPelasDivinasDeFabrica"/> quando o disco nao diz nada.
	/// </summary>
	public bool? CPelasDivinas;

	/// <summary>
	/// (2026-10-23) O LADO DO BOTAO PRA QUEM NUNCA O APERTOU (save de antes dele, personagem novo): AS DIVINAS PRIMEIRO, que e o que o C ja
	/// fazia pra quem tem ki divino (o mais forte e a divina) -- e o que o despertar promete ("as formas divinas da sua linhagem (tecla
	/// C)", `GameServer.GodKi.cs`). DECISAO MINHA (o dono decidiu o botao, nao o padrao); quem quer as mortais aperta uma vez.
	/// </summary>
	public const bool CPelasDivinasDeFabrica = true;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--formasteclasteste`, `--diagformasteclas` e `pformas`): o C ignora a familia escolhida e volta ao "o mais
	/// forte vence" de todos -- o jogo de antes, em que quem tinha ki divino caia sempre na forma divina. Lido pelo proprio
	/// <see cref="Proxima"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool CSurdoAFamiliaDeTeste;

	/// <summary>
	/// (2026-10-29) O C DUPLO PASSA PELO POTENTIAL UNLEASHED? O irmao do <see cref="CPelasDivinas"/>, pelo mesmo desenho -- o pedido 153, o
	/// dono: *"opção de mudar de tipo de transformação ao apertar c duas vezes, isso ja tem pro god mas pro potential unsleashed, vc n consegue
	/// voltar a usar ssj ao apertar c duas vezes, so se vc colocar as formas de ssj nas teclas"*. O Potential Unleashed (16x a 32x, da base)
	/// ganha de todo degrau mortal que sai da base, e o "mais forte vence" do <see cref="Proxima"/> o escolhia sempre. `false` = a linha do
	/// Mistico vira RESERVA, como a outra familia: o C sobe por todo o resto primeiro, e ela so entra quando nada mais subir (o Prodigial no
	/// Mistico ainda chega no Beast). A tecla dele continua indo direto. `null` = corpo sem dono (NPC, IA), a regra de sempre; quem preenche
	/// pro jogador e o login (`GameServer.RestaurarFormaEDisciplina`), com <see cref="CPeloMisticoDeFabrica"/> quando o disco nao diz nada.
	/// </summary>
	public bool? CPeloMistico;

	/// <summary>(2026-10-29) O lado do botao pra quem nunca o apertou: o Potential Unleashed NO C, o que o C ja fazia.</summary>
	public const bool CPeloMisticoDeFabrica = true;

	/// <summary>
	/// (2026-10-29) DEFEITO INJETADO (bancada `--formasteclasteste`): o C ignora o botao do Potential Unleashed -- o jogo de antes. Lido pelo
	/// proprio <see cref="Proxima"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool CSurdoAoMisticoDeTeste;

	public FormaDef? Def => Catalogo.Def(Atual);

	public bool NaBase => Atual == Catalogo.IdBase;

	/// <summary>Esta forma esta LIBERADA pra este personagem? E o que os gates perguntam.</summary>
	public bool Despertou(string id) => Liberadas.Contains(Catalogo.Rede(id));

	/// <summary>
	/// LIBERA uma forma SEM consumir a estreia dela.
	///
	/// E a metade do antigo `JaDespertou.Add` que serve pra conquista vinda de fora da escada: o
	/// Oozaru Dourado dominado abre o SSJ4, mas a cena do SSJ4 continua devendo. Devolve TRUE se
	/// esta chamada e que abriu (pra quem quiser anunciar a conquista uma vez so).
	/// </summary>
	public bool Liberar(string id) => Liberadas.Add(Catalogo.Rede(id));

	/// <summary>A estreia desta forma ja foi assistida?</summary>
	public bool JaViuAEstreia(string id) => EstreiaVista.Contains(Catalogo.Rede(id));

	/// <summary>
	/// Multiplicador que o <c>Fighter.ssjBuff</c> recebe.
	///
	/// As formas ABSOLUTAS (divinas) tambem saem por aqui: no DM elas moram em `god_form_mult` e
	/// nao em `ssjBuff`, mas la o `powerlevel()` soma as duas coisas no mesmo ponto. Como aqui so
	/// se esta em UMA forma por vez, o valor final e o mesmo -- e o campo
	/// <see cref="FormaDef.Absoluta"/> existe pra quem for empilhar God Ki sobre SSJ um dia saber
	/// que aquele numero SUBSTITUI, nao multiplica.
	///
	/// O PARAMETRO ERA UM `bool diluido` E VIROU O PERFIL INTEIRO, e nao por gosto: a curva do
	/// Mistico le a LINHAGEM e a maestria de KI DIVINO de quem esta na forma (ver
	/// <see cref="FormaDef.EscalaComGodKi"/>), e o booleano ja era um pedaco do perfil viajando
	/// sozinho. Com o tipo trocado, quem calcula poder sem saber de quem e o poder nao compila --
	/// que era o unico jeito de garantir que o Prodigial nao ganhasse 16x calado.
	/// </summary>
	public double Multiplicador(PerfilDeFormas perfil) =>
		NaBase ? 1 : Catalogo.Multiplicador(Atual, Maestria, perfil, CombateSegundos, LoucuraSegundos);

	public double DrenoPorSegundo() => Catalogo.DrenoPorSegundo(Atual, Maestria);

	/// <summary>(2026-10-25) O dreno com a barra de poder em <paramref name="liberacao"/> (0,01 a 1) -- ver `Catalogo.DrenoPorSegundo` com a liberacao.</summary>
	public double DrenoPorSegundo(double liberacao) => Catalogo.DrenoPorSegundo(Atual, Maestria, liberacao);

	/// <summary>
	/// (2026-10-26) O dreno em PONTOS de Ki por segundo -- o que o tique cobra, qualquer que seja o tanque de quem esta na forma. Ver
	/// `Catalogo.PontosDeDrenoPorSegundo`.
	/// </summary>
	public double PontosDeDrenoPorSegundo(double liberacao = 1) => Catalogo.PontosDeDrenoPorSegundo(Atual, Maestria, liberacao);

	/// <summary>
	/// ESTE DEGRAU ESTA NO CAMINHO DA TECLA C DESTE PERSONAGEM? So diz NAO pro RAMO LATERAL de quem
	/// desligou os grades (ver <see cref="GradesLigados"/>).
	///
	/// ============================ PUBLICO PORQUE E FUNIL, E O FUNIL E A MENSAGEM ============================
	/// Quem pergunta sao dois: o <see cref="Proxima"/> (o seletor) e o `PorQueNao` (a frase que o
	/// jogador ouve quando nao ha degrau). Sao exatamente os dois que este arquivo ja avisou que
	/// divergem quando a regra e escrita duas vezes -- e aqui a divergencia teria voz: com os grades
	/// desligados e o SSJ2 ainda trancado, um `PorQueNao` que continuasse enxergando o Grade 2
	/// responderia *"voce precisa de 50% de maestria"* -- falando de um degrau que o jogador acabou de
	/// tirar do caminho -- em vez da recusa do SSJ2, que e a que o dono pediu que ele ouvisse.
	/// ======================================================================================================
	///
	/// **RAMO LATERAL E MAIS GERAL QUE "GRADE" DE PROPOSITO.** Escrever "menos o grade2 e o grade3" daria o
	/// mesmo resultado hoje e mentiria no dia do proximo ramo.
	///
	/// (2026-10-19) **E A CASCA FICA SEMPRE NO CAMINHO.** As supressoes do Frost Demon tambem sao
	/// <see cref="FormaDef.ForaDoTronco"/>, e esta linha dizia que elas "valem menos que a forma em que se esta e
	/// nunca foram oferecidas". Pro Mutante isso e falso: da 1a Forma ele SOBE pela 2a, pela 3a e pela 4a (ver o
	/// passo 5b do <see cref="Avaliar"/>), e cada uma vale mais que a de baixo. Com os grades desligados elas sairiam
	/// do caminho junto com os grades -- e o Mutante ficaria preso na 1a Forma pra sempre, sem degrau pra subir.
	/// </summary>
	public bool NoCaminhoDoC(FormaDef d) => !d.ForaDoTronco || GradesLigados != false || (EhCasca(d) && !CascaSaiDoCaminhoDeTeste);

	/// <summary>
	/// DEFEITO INJETADO (bancada `--frostteste`): com os grades desligados as cascas do Mutante saem do caminho da tecla C junto com
	/// eles -- o jogo de antes, em que ele ficava preso na 1a Forma. Lido pelo proprio <see cref="NoCaminhoDoC"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool CascaSaiDoCaminhoDeTeste;

	/// <summary>
	/// (2026-10-19) ESTE DEGRAU E UMA CASCA? -- fora do tronco, mais fraco que a base e de graca (`Catalogo.PodeSerRepouso`).
	/// Sao as quatro supressoes do Frost Demon e nada mais: os grades tambem sao ramo lateral, mas valem MAIS que a base.
	/// </summary>
	private static bool EhCasca(FormaDef d) => d.ForaDoTronco && Catalogo.PodeSerRepouso(d) && d.Mult[0] < 1;

	/// <summary>
	/// O PROXIMO DEGRAU a partir de onde se esta: o mais FORTE que estiver aberto agora.
	///
	/// Nao e "o de baixo mais um". Do SSJ1 saem tres caminhos (grade 2, grade 3 e o SSJ2), e quem
	/// dominou o SSJ1 (6x) passa direto pelos grades -- eles ficam obsoletos de proposito. Escolher
	/// pelo multiplicador e o que faz isso acontecer sozinho, sem lista de excecoes.
	///
	/// ============================ E A PREFERENCIA DO JOGADOR PASSA NA FRENTE DISSO ============================
	/// O "mais forte vence" e uma boa regra e uma decisao TOMADA POR ALGUEM: com o SSJ1 dominado (6x)
	/// ela apaga os grades (3x e 4x) da escada, e o dono pediu o contrario em voz alta -- *"no ssj1
	/// (masterizado ou nao) apertar C duas vezes passa pelos grades antes do ssj2"*. Nao da pra
	/// atender isso mexendo em multiplicador (o Grade 2 nao PODE valer mais que um SSJ1 dominado, ou
	/// dominar a forma passaria a ser castigo): o que muda e a ORDEM da escolha, e so pra quem pediu.
	/// ========================================================================================================
	///
	/// (2026-10-23) **E A FAMILIA TAMBEM** -- ver <see cref="CPelasDivinas"/>: a escolhida primeiro, a outra de reserva. Cada passada e o
	/// seletor inteiro de sempre (o ramo lateral dos grades e o mais forte), so que restrito a uma familia.
	/// </summary>
	public FormaDef? Proxima(double bpBase, PerfilDeFormas perfil)
	{
		// (2026-10-29, o pedido 153) O POTENTIAL UNLEASHED FORA DO C: primeiro tudo sem a linha do Mistico, e ela de reserva. Ver `CPeloMistico`.
		if (CPeloMistico == false && !CSurdoAoMisticoDeTeste)
			return ProximaPelaFamilia(bpBase, perfil, semMistico: true) ?? ProximaPelaFamilia(bpBase, perfil, semMistico: false);
		return ProximaPelaFamilia(bpBase, perfil, semMistico: false);
	}

	/// <summary>A FAMILIA DO JOGADOR, E A OUTRA DE RESERVA (`CPelasDivinas`) -- com ou sem a linha do Mistico (`CPeloMistico`).</summary>
	private FormaDef? ProximaPelaFamilia(double bpBase, PerfilDeFormas perfil, bool semMistico)
	{
		// e o `is bool` e literal: `null` e corpo sem dono (NPC, IA) e cai na regra de sempre, numa passada so. Ver `CPelasDivinas`.
		if (CPelasDivinas is bool divinas && !CSurdoAFamiliaDeTeste)
			return ProximaDaFamilia(divinas, bpBase, perfil, semMistico) ?? ProximaDaFamilia(!divinas, bpBase, perfil, semMistico);
		return ProximaDaFamilia(null, bpBase, perfil, semMistico);
	}

	/// <summary>
	/// O SELETOR DE SEMPRE (o ramo lateral dos grades, depois o mais forte acima de mim), restrito a UMA familia -- `true` so as divinas,
	/// `false` so as mortais -- ou a todas (`null`), e sem a linha do Mistico quando <paramref name="semMistico"/>. Ver <see cref="Proxima"/>.
	/// </summary>
	private FormaDef? ProximaDaFamilia(bool? divinas, double bpBase, PerfilDeFormas perfil, bool semMistico)
	{
		// COM OS GRADES LIGADOS, O RAMO VEM ANTES DO TRONCO -- e o `== true` e literal: `null` e
		// corpo sem dono (NPC, IA) e cai na regra de sempre. Ver `GradesLigados`.
		if (GradesLigados == true && ProximoRamoLateral(divinas, bpBase, perfil) is { } ramo) return ramo;

		FormaDef? melhor = null;
		double melhorMult = Multiplicador(perfil);

		foreach (FormaDef d in Catalogo.Todas)
		{
			if (d.Id == Atual || d.Id == Catalogo.IdBase) continue;
			if (!DaFamilia(d, divinas)) continue;
			if (semMistico && d.Linha == LinhaDeForma.Mistico) continue;
			if (!NoCaminhoDoC(d)) continue;
			if (Avaliar(d.Id, bpBase, kiFracao: 1, caido: false, perfil) != RecusaForma.Pode) continue;
			double m = Catalogo.Multiplicador(d.Id, Maestria, perfil, CombateSegundos);
			if (m <= melhorMult) continue;
			melhorMult = m;
			melhor = d;
		}
		return melhor;
	}

	/// <summary>
	/// O PROXIMO RAMO LATERAL DO MEU PROPRIO DEGRAU -- o MENOR que ainda esta acima de mim. Nulo
	/// quando nao ha (ou quando ele esta trancado, que e a mesma coisa pra quem aperta o C).
	///
	/// ============================ POR QUE O TRONCO E CALCULADO, E NAO E "A FORMA ATUAL" ============================
	/// Estando no Grade 2, a pergunta certa nao e "que ramo sai do Grade 2?" (nenhum -- os dois grades
	/// saem do SSJ1) e sim "que outro ramo sai do MESMO degrau de onde eu sai?". Sem isso o Grade 3
	/// ficaria inalcancavel pelo C: do Grade 2 a escolha pularia direto pro SSJ2, que e exatamente o
	/// que o dono NAO quer com os grades ligados.
	/// ===========================================================================================================
	///
	/// **E ELE SOBE, NUNCA DESCE**: `Ordem` maior que a minha. E o que impede o C de oferecer o Grade
	/// 2 a quem ja esta no Grade 3 -- um vaivem infinito entre dois degraus, com a escada travada
	/// embaixo pra sempre.
	///
	/// NADA AQUI AFROUXA GATE: o candidato passa pelo <see cref="Avaliar"/> inteiro, igual ao do
	/// tronco. Um grade sem a maestria exigida simplesmente nao existe pra esta funcao, e a escolha
	/// escorrega pro caminho normal.
	/// </summary>
	private FormaDef? ProximoRamoLateral(bool? divinas, double bpBase, PerfilDeFormas perfil)
	{
		if (Def is not { } agora) return null;   // na base nao ha ramo nenhum pra oferecer

		FormaDef tronco = agora.ForaDoTronco ? Catalogo.Anterior(agora) ?? agora : agora;

		FormaDef? menor = null;
		foreach (FormaDef d in Catalogo.Todas)
		{
			if (!d.ForaDoTronco || d.Linha != tronco.Linha) continue;
			if (!DaFamilia(d, divinas)) continue;
			if (Catalogo.Anterior(d)?.Id != tronco.Id) continue;   // ramo de outro degrau
			if (d.Ordem <= agora.Ordem) continue;                  // ja passei por ele
			if (Avaliar(d.Id, bpBase, kiFracao: 1, caido: false, perfil) != RecusaForma.Pode) continue;
			if (menor == null || d.Ordem < menor.Ordem) menor = d;
		}
		return menor;
	}

	/// <summary>
	/// (2026-10-23) ESTA FORMA E DA FAMILIA PEDIDA? `null` = qualquer uma. A divisao e a que o jogo ja tinha -- `DespertarDivino.EhFormaDivina`
	/// (a forma que PEDE ki divino) -- e nao uma lista de ids: a forma divina que entrar no catalogo amanha ja nasce do lado certo do botao.
	/// </summary>
	private static bool DaFamilia(FormaDef d, bool? divinas) => divinas is not bool quer || DespertarDivino.EhFormaDivina(d) == quer;

	// =====================================================================
	// (2026-10-23) A TECLA DE FORMA QUE VAI DIRETO -- o adendo do dono
	// =====================================================================
	/// <summary>
	/// A MAESTRIA, NA PROPRIA FORMA, QUE DEIXA A TECLA DELA PULAR OS DEGRAUS DE ANTES. O dono: *"formas com acima de 50% de maestria q estao
	/// colocadas em teclas, podem sim pular etapas anteriores, entao um cara na base q tem 50% do ssj poderia ir da base direto pro ssj3 se
	/// ele colocou uma tecla pra ela"* -- e a decisao dele: a maestria e a DA FORMA DA TECLA (o SSJ3 com 50% sai da base pela tecla dele),
	/// e abaixo disso a tecla continua pedindo o degrau anterior. Ver <see cref="VaiDiretoPelaTecla"/>.
	/// </summary>
	public const double MaestriaQuePulaDegrau = 50;

	/// <summary>
	/// A TECLA DESTA FORMA VAI DIRETO, SEM O CAMINHO? So a pergunta FECHADA da tecla de forma (o `Avaliar` com `pelaTecla`, que so o
	/// `GameServer.TransformarPara` passa) faz esta pergunta -- o C, o `PorQueNao`, o recuo, a raiva e os NPCs continuam na escada de sempre.
	///
	/// ============================ AS TRES LINHAS SAO AS TRES METADES DO PEDIDO ============================
	///   * **JA USADA**: a tecla so lista forma que o corpo ja assumiu (`Client/FormasDespertas.cs`), e o servidor confere isso pela
	///     mesma prova que guarda a cinematica -- `Liberadas`. Sem esta linha um pacote forjado (ou a tecla de outro personagem, a ligacao
	///     e de MAQUINA) pularia o caminho de uma forma que o corpo nunca alcancou -- o caso real e a barra UNICA do Frost Demon, que da
	///     50% a evolucao final antes de ele ter estado nela (`Catalogo.ChaveDaMaestria`);
	///   * **A DIVINA VAI DIRETO, sem condicao de maestria** -- o dono: *"coloque q as transformacoes divinas podem ser colocadas em teclas
	///     assim indo direto pra elas"* (o Blue da base, o SSG de dentro do Super Saiyajin);
	///   * **A MORTAL, com 50% de maestria NELA** (<see cref="MaestriaQuePulaDegrau"/>).
	/// =======================================================================================================
	///
	/// O QUE ELA PULA E SO O CAMINHO: o degrau anterior (passo 5), a casca de baixo (5b) e, nas divinas, a forma em que o corpo precisa
	/// estar (passo 4). Todas as outras portas continuam -- a linha, a classe, o ki divino, o poder, o Ki minimo, a maestria que a propria
	/// forma cobra (o SSJ3 ainda pede 50% do SSJ2) e a raiva de quem nunca a despertou (que aqui nem chega: ja usada = desperta).
	/// </summary>
	public bool VaiDiretoPelaTecla(FormaDef d)
	{
		if (!Despertou(d.Id) && !PulaFormaNuncaUsadaDeTeste) return false;
		if (DespertarDivino.EhFormaDivina(d)) return !DivinaPedeOCaminhoDeTeste;
		return Maestria.De(d.Id) >= MaestriaQuePulaDegrau && !MaestriaNaoPulaDeTeste;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--formasteclasteste`, `--diagformasteclas` e `pformas`): a forma DIVINA na tecla volta a pedir o caminho (o Blue so de
	/// dentro do Super Saiyajin, o SSG so da base) -- o jogo de antes. Lido pela propria linha do <see cref="VaiDiretoPelaTecla"/>.
	/// </summary>
	public static bool DivinaPedeOCaminhoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--formasteclasteste`, `--diagformasteclas` e `pformas`): a forma com 50%+ de maestria na tecla volta a
	/// pedir o degrau anterior -- o jogo de antes. Lido pela propria linha do <see cref="VaiDiretoPelaTecla"/>.
	/// </summary>
	public static bool MaestriaNaoPulaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `--formasteclasteste` e `pformas`): a tecla pula o caminho tambem de uma forma que o corpo NUNCA assumiu.
	/// Lido pela propria linha do <see cref="VaiDiretoPelaTecla"/>.
	/// </summary>
	public static bool PulaFormaNuncaUsadaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancadas `raiva` e `--raivateste`): a raiva COMUM abre as formas pelo MESMO preco da
	/// furia extrema -- o passo 9 do <see cref="Avaliar"/> deixa de cobrar o agio.
	/// </summary>
	public static bool RaivaComumSemAgioDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada <c>--irritadoteste</c>): o irritado paga a porta x1, o preco da furia. Lido pelo
	/// passo 9b do <see cref="Avaliar"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool IrritadoSemPortaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada <c>--irritadoteste</c>): o irritado nao abre forma nenhuma -- o jogo de antes. Lido
	/// pelo passo 9 do <see cref="Avaliar"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool IrritadoNaoAbreFormaDeTeste;

	/// <summary>
	/// DA PRA IR PRA ESTA FORMA AGORA?
	///
	/// ============================ A ORDEM DAS CHECAGENS E A MENSAGEM ============================
	/// Ela e a do original de proposito: dizer "falta poder" pra quem so precisa treinar a forma
	/// anterior manda a pessoa fazer a coisa errada por horas. O caso mais caro e o SSJ4 -- quem
	/// ouvir "falta BP" vai treinar, quando o que falta e ter virado Oozaru Dourado uma vez.
	/// =========================================================================================
	/// </summary>
	/// <param name="fatorDaPorta">
	/// QUANTO DA PORTA DE BP ESTA TENTATIVA PAGA. 1 = a porta inteira (todo mundo, sempre);
	/// <see cref="Jandirus.Core.Skills.Discipulado.FatorAssistido"/> = metade, e e a transformacao
	/// assistida por um mestre (`MST_HALF`).
	///
	/// ============================ ELE ENTRA NO FUNIL, E NAO DEPOIS ============================
	/// A tentacao e cobrar a porta cheia aqui e dar o desconto no chamador ("se recusou por poder e
	/// tem mestre, deixa passar"). Isso faz a MENSAGEM mentir: o `PorQueNao` continuaria dizendo
	/// "ainda esta alem do seu alcance" pra uma forma que o mestre acabou de abrir, e a aba Formas
	/// do cliente pintaria de cinza um degrau alcancavel. Uma casa so -- esta.
	/// ====================================================================================
	/// </param>
	/// <summary>
	/// DEFEITO INJETADO (bancada `--godkitteste`): quem esta na Fury volta a trocar de forma pela escada sem
	/// recolhe-la -- a forma do titulo vira um degrau que qualquer outro atropela. Lido pelo passo 0a do
	/// <see cref="Avaliar"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool SaiDaFuryPelaEscadaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--frostteste`): a casca de baixo deixa de ser cobrada -- o Mutante volta a pular da 1a Forma
	/// direto pra forma base num aperto so. Lido pelo passo 5b do <see cref="Avaliar"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool PulaACascaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v021teste`): a forma CONCEDIDA volta a cobrar o degrau de baixo da linha dela -- o
	/// Orange so sairia de dentro do Super Namekuseijin. Lido pelo passo 5 do <see cref="Avaliar"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool ConcedidaCobraODegrauDeTeste;

	/// <param name="pelaTecla">
	/// (2026-10-23) A PERGUNTA E A DA TECLA DE FORMA (`GameServer.TransformarPara`, e so ele): a forma ja usada que e divina, ou que tem
	/// 50% de maestria nela, vai direto -- ver <see cref="VaiDiretoPelaTecla"/>. OPT-IN DE PROPOSITO: este funil tambem responde o C, o
	/// `PorQueNao`, o recuo, a IA, o sorteio dos NPCs e a subida pela raiva (que depende do `ForaDeOrdem` pra achar os degraus do meio,
	/// `SubidaPelaRaiva.DegrausAte`) -- e nenhum deles pode pular degrau.
	/// </param>
	public RecusaForma Avaliar(string alvo, double bpBase, double kiFracao, bool caido,
							   PerfilDeFormas perfil, double fatorDaPorta = 1, bool pelaTecla = false)
	{
		if (alvo == Atual) return RecusaForma.JaEsta;
		if (alvo == Catalogo.IdBase) return RecusaForma.Pode;   // descer sempre pode
		if (caido) return RecusaForma.Caido;

		// (2026-10-17) A LARVA DO BIO-ANDROIDE ESTA SELADA (o adendo do dono: o poder selado; e ela fica sempre relaxada): nenhuma forma entra
		// por cima da carapaca -- nem pela tecla, nem pela raiva, nem pelo admin. Descer continua podendo (logo acima). `FormaErrada` e a recusa
		// que ja quer dizer "o corpo nao esta no estado que essa forma pede".
		if (perfil.EmLarva) return RecusaForma.FormaErrada;

		// (2026-12-06, o pedido 301) DE MACACO GIGANTE NAO SE SOBE A ESCADA -- o dono: *"ao virar oozaru e virar ssj type c o personagem volta
		// pra base e staca os buffs do oozaru com ssj type c"*. A fera e um estado ao lado da escada (`ServerPlayer.Oozaru`), e este funil nao
		// sabia dela: a forma entrava por cima do macaco, com o multiplicador dela VEZES o da fera (medido em 2026-12-06: o C-Type do Lendario,
		// 16,8x, com os 1,5x do macaco por cima), e o boneco trocava o corpo de macaco pelo da forma. No DM as duas ocupam o mesmo lugar
		// (`slot = sFORM`) e a segunda e recusada. Por aqui respondem o C, a tecla de forma, o que o cerebro le (`LerCapacidades`), a raiva e
		// o mestre. Descer continua podendo (logo acima).
		if (perfil.EmFera) return RecusaForma.FormaErrada;

		FormaDef? d = Catalogo.Def(alvo);
		if (d == null) return RecusaForma.ForaDeOrdem;

		// ============================ 0. NAO SE SOBE PRO OOZARU ============================
		// "n transforma apertando C, ele n e da linha do ssj" -- e era literalmente o que acontecia:
		// `Proxima()` varre `Catalogo.Todas`, a linha do Oozaru esta ABERTA pra qualquer Saiyajin
		// (`LinhasAbertas`, Formas.cs:1078) e a entrada `oozaru` nao tem porta nenhuma -- sem
		// `PortaBp`, sem `PedeMaestria`, com o degrau anterior sendo a base. Ela avaliava `Pode` e,
		// valendo 1,5x contra 1x da base, era o degrau MAIS FORTE disponivel pra quem ainda nao
		// alcancou o SSJ1. Apertar C numa noite qualquer punha `Atual = "oozaru"` -- o slot da
		// ESCADA -- enquanto `ServerPlayer.Oozaru` (o estado paralelo de verdade) continuava `Nao`.
		//
		// A guarda mora AQUI e nao no `Proxima` porque `Avaliar` e o funil: `Proxima` (tecla C),
		// `PorQueNao` (a mensagem), o `DirectSSJ` do admin e a aba Formas do cliente passam todos
		// por ela. Ligar num chamador e esquecer do outro e o erro que mais se repetiu neste port.
		//
		// `LinhaFechada` e a recusa CERTA e nao um atalho: o `PorQueNao` ja a filtra da mensagem
		// ("aquela escada nao e desta pessoa"), e dizer "voce nao pode subir pro Oozaru" ensinaria
		// que existe um jeito de subir. Nao existe -- existe a lua.
		// ==================================================================================
		if (Catalogo.NaoSeSobePraEla(d)) return RecusaForma.LinhaFechada;

		// 0a. QUEM ESTA NUMA FORMA DE TITULO (a Fury) NAO TROCA DE FORMA SEM RECOLHE-LA. Ver
		//     `Catalogo.SoPeloTitulo`: ela ocupa o slot de forma (`slot = sFORM`, `GodOfDestruction.dm:395`), e o
		//     `startbuff` recusa um segundo buff no mesmo slot (`buffs.dm:110-113`). `FormaErrada` e a recusa que ja
		//     quer dizer "o corpo nao esta no estado que essa forma pede".
		//
		//     A OUTRA METADE -- ninguem ENTRA na Fury por aqui -- nao precisa de linha: a `AbrirLinhas` nao abre a
		//     linha dela pra perfil nenhum (o portao e o titulo, que o catalogo nao conhece), entao o passo 1 a
		//     recusa por `LinhaFechada`. Quem a liga e o servidor (`GameServer.KitDoDeus.EntrarNaFury`).
		if (!SaiDaFuryPelaEscadaDeTeste && Catalogo.SoPeloTitulo(Def)) return RecusaForma.FormaErrada;

		// 0a'. (2026-10-16) A FORMA PURA DO CORRUPTED MAJIN TAMBEM NAO SE TROCA PELA ESCADA: ela e o corpo dele agora, e quem a
		//      troca e a saga (absorver alguem, enlouquecer, dormir). Ver `Catalogo.FormaDoMajinPuro`. Descer continua podendo
		//      (a linha do `IdBase`, la em cima) -- e e o REPOUSO dele que responde pra onde se desce (`PerfilDeFormas.PisoProprio`).
		if (Catalogo.FormaDoMajinPuro(Def)) return RecusaForma.FormaErrada;

		// 0b. A FORMA CONCEDIDA. Ver `FormaDef.SoPorConcessao`.
		//
		// ============================ A CONCESSAO VEM ANTES DA LINHA, E NO LUGAR DELA ============================
		// O Mistico e dado pelo ritual de um Kaioshin a QUALQUER raca -- inclusive a quem nao tem
		// escada nenhuma aberta. Perguntar `LinhasAbertas` primeiro devolveria `LinhaFechada` pro
		// Namekiano que acabou de receber o dom, e a mensagem diria "aquela escada nao e desta
		// pessoa" sobre uma forma que e dele por decisao de outro jogador.
		//
		// E a ordem tambem escolhe a MENSAGEM certa pro caso oposto -- o Prodigial com ki divino,
		// que TEM a linha aberta e mesmo assim nao tem o Mistico: ele precisa ouvir "ninguem te
		// concedeu isso" e nao "falta poder", senao vai treinar por horas atras de uma forma que
		// nao se treina.
		// ====================================================================================================
		if (d.SoPorConcessao && !Despertou(d.Id)) return RecusaForma.NaoConcedida;

		// 1. A LINHA E DESTE PERSONAGEM? Um Saiyajin comum nao tem o ladder do Legendary Primal, e
		//    quem nao despertou o ki divino nao tem as divinas. A forma CONCEDIDA pula esta
		//    pergunta: quem concedeu ja respondeu por ela.
		//
		//    POR UMA LINHA SO, E SEM MONTAR O CONJUNTO. Era `Catalogo.LinhasAbertas(perfil).Contains(...)`: um
		//    `HashSet` novo (168 B) por chamada -- e o `Proxima` chama esta funcao pra CADA entrada do catalogo,
		//    entao a leitura de capacidades da IA (1 Hz por corpo) montava 43 conjuntos iguais pra responder
		//    sim ou nao 43 vezes: 7.224 B por leitura, 4.816 B por tique com 20 corpos (secao 12 da
		//    `--iateste`). A regra continua escrita UMA vez (`Catalogo.AbrirLinhas`); aqui ela so e anotada
		//    num `ulong` na pilha em vez de num conjunto.
		if (!d.SoPorConcessao && !Catalogo.LinhaAberta(perfil, d.Linha))
			return RecusaForma.LinhaFechada;

		// 2. LINHAGEM E CLASSE.
		if (d.PedeLinhagem.Length > 0
			&& !string.Equals(perfil.Linhagem, d.PedeLinhagem, StringComparison.OrdinalIgnoreCase))
			return RecusaForma.SemLinhagem;

		if (d.PedeClasseUmaDe.Length > 0 && !Bate(d.PedeClasseUmaDe, perfil.Classe))
			return RecusaForma.SemClasse;

		// A ORIGEM CASA COM LINHAGEM **OU** CLASSE -- ver FormaDef.PedeOrigemUmaDe. E o que faz
		// "God e Blue sao do Saiyajin de linhagem normal e do meio-Saiyajin New Generation" caber
		// num campo, sendo que a primeira metade mora no SaiyanLineage e a segunda no Class.
		if (d.PedeOrigemUmaDe.Length > 0
			&& !Bate(d.PedeOrigemUmaDe, perfil.Linhagem) && !Bate(d.PedeOrigemUmaDe, perfil.Classe))
			return RecusaForma.SemLinhagem;

		// A CLASSE QUE TEM A VARIANTE PERDE A ORIGINAL. "Rose NO LUGAR do Blue"
		// (`statsaiyan.dm:157`), e o Prodigial "NAO tem SSG/Blue" (`godki.dm:349`). Sem esta
		// checagem a classe teria as duas -- e escolher entre 32x e 32x nao e escolha, e ruido.
		//
		// PELO `Bate`, E NAO POR UM LAMBDA -- e o lambda custava bem mais do que a linha sugeria. Ele capturava o
		// PARAMETRO `perfil`, e o C# cria o objeto da captura NA ENTRADA do metodo, e nao nesta linha: TODA
		// chamada do `Avaliar` pagava 88 B (uma copia do `PerfilDeFormas` no heap), inclusive as que saem na
		// primeira linha -- 46 por `Proxima`, 4.048 B por leitura de capacidades da IA --, e quem chegava ate
		// aqui pagava ainda o delegate (64 B). `string.Equals(a, b, OrdinalIgnoreCase)` e simetrico: trocar os
		// lados dos argumentos nao muda resposta nenhuma.
		if (Bate(d.ProibidoParaClasse, perfil.Classe))
			return RecusaForma.SemClasse;

		// ============================ 2b. A FORMA QUE SE COMPRA -- ver FormaDef.PedeFlag ============================
		// LOGO DEPOIS DA CLASSE E BEM ANTES DA PORTA DE BP, e a ordem e a mensagem (cabecalho desta
		// funcao). O Namekuseijin que nao comprou a `SuperNamek` esta a UM ponto de marco da forma; se a
		// porta de BP falasse primeiro, ele ouviria "ainda esta alem do seu alcance" e iria TREINAR --
		// exatamente o erro que o cabecalho descreve pro SSJ4, e aqui ele custaria mais caro, porque o
		// Super Namekuseijin nem tem degrau anterior pra treinar.
		//
		// Depois da classe e nao antes: "esta escada nao e da sua raca" e uma verdade mais grave que
		// "voce nao comprou", e dizer a segunda pra quem esbarra na primeira ensinaria que gastar um
		// ponto resolveria.
		// ==========================================================================================================
		if (d.PedeFlag is { } flag && perfil.Flag(flag.Campo) < flag.Minimo)
			return RecusaForma.SemHabilidade;

		// 3. A FORMA DE OUTRA LINHA. E o pre-requisito do SSJ4 -- ver FormaDef.PedeFormaDespertada.
		if (d.PedeFormaDespertada.Length > 0 && !Despertou(d.PedeFormaDespertada))
			return RecusaForma.SemFormaAnterior;

		// 4. A FORMA EM QUE O CORPO ESTA AGORA (as divinas: SSJ + ki divino). Ver PedeFormaAtual.
		//
		// A CAMADA DE BAIXO TAMBEM VALE, e sem isso a linha divina seria um beco: quem esta em Blue
		// (32x) nunca desceria voluntariamente pro Grade 2 (3x) so pra poder subir de novo -- o
		// seletor automatico so oferece o que e MAIS FORTE, entao o Blue Evolution nunca sairia.
		// Subir a partir do Blue empurra as duas metades de uma vez, que e o que o DM faz: la `ssj`
		// e `godki` sao vars separadas e ascender mexe so na primeira.
		//
		// (2026-10-23) A TECLA DE UMA FORMA DIVINA JA USADA NAO PEDE A CAMADA -- o dono: "o Blue da base, o SSG de dentro do Super
		// Saiyajin". So este passo, o 5 e o 5b leem o `vaiDireto`: e o CAMINHO que a tecla pula, e mais nada. Ver `VaiDiretoPelaTecla`.
		bool vaiDireto = pelaTecla && VaiDiretoPelaTecla(d);
		if (d.PedeFormaAtual.Length > 0
			&& !Bate(d.PedeFormaAtual, Atual) && Atual != Catalogo.IdAnterior(d) && !vaiDireto)
			return RecusaForma.FormaErrada;

		// ============================ 4b. A FORMA QUE A ATUAL **PROIBE** -- ver FormaDef.ProibidoComFormaAtual ============================
		// O `!ssj` do `Cell4()` (`CellFormBuff.dm:74`), e o lado que o DM NAO tem. La as duas escadas
		// dividem a `mob/var/ssj`, entao a Super Perfeita fecha a porta do SSJ por acidente feliz e o
		// SSJ2 ATROPELA a Super Perfeita por acidente infeliz -- 8x virando 1,75x na segunda vez que
		// o jogador aperta Transform, sem uma mensagem.
		//
		// Aqui a proibicao e simetrica de proposito: a entrada nomeia as formas que a bloqueiam, e o
		// mesmo campo e lido nos dois sentidos. Quem esta em Super Perfeita ouve "essa forma nao
		// entra por cima da que voce esta" em vez de perder oito vezes o proprio poder calado.
		//
		// `FormaErrada` E A RECUSA CERTA e nao uma nova: ela ja quer dizer "o corpo nao esta no
		// estado que essa forma pede", e o `PorQueNao` ja a traduz. Uma recusa propria diria a mesma
		// coisa com outro nome.
		// ==========================================================================================================================
		if (d.ProibidoComFormaAtual.Length > 0 && Bate(d.ProibidoComFormaAtual, Atual))
			return RecusaForma.FormaErrada;
		if (Catalogo.Def(Atual) is { ProibidoComFormaAtual.Length: > 0 } agora
			&& Bate(agora.ProibidoComFormaAtual, alvo))
			return RecusaForma.FormaErrada;

		// 4c. O DEGRAU DE BIO-ANDROIDE. Ver FormaDef.PedeEstagioBio -- e o `cell3 == 1 &&
		//     form3cantrevert` do `Cell4()`, que aqui e um numero porque o degrau perfeito ja e o 4.
		if (d.PedeEstagioBio > 0 && perfil.EstagioBio < d.PedeEstagioBio)
			return RecusaForma.SemFormaAnterior;

		// 4d. A FORMA QUE O BIO DE LABORATORIO NAO ALCANCA PELO CAMINHO NORMAL -- so o `ssj2`, e o
		//     porque esta inteiro em `FormaDef.NegadaAoBioDeLaboratorio`. `EstagioBio > 0` E o "saiu
		//     de um tanque": nenhum outro corpo do jogo tem degrau de bio.
		//
		//     `NaoConcedida` e a recusa CERTA e nao um atalho: ela ja quer dizer "esta forma nao se
		//     conquista, alguem (ou alguma coisa) tem que abri-la", e o `PorQueNao` ja a traduz. Pro
		//     bio quem abre e a propria morte.
		if (d.NegadaAoBioDeLaboratorio && perfil.EstagioBio > 0 && !Despertou(d.Id))
			return RecusaForma.NaoConcedida;

		// 5. O DEGRAU ANTERIOR DA PROPRIA LINHA. Nao da pra pular.
		//
		// QUANDO A FORMA E UMA CAMADA (PedeFormaAtual preenchido), o anterior e cobrado por ter
		// sido DESPERTADO e nao por estar nele: quem vai virar Blue esta em SSJ1, nao em SSG --
		// exigir "estar no SSG" tornaria o Blue inalcancavel, que e o defeito que esta bancada ja
		// pegou duas vezes nesta sessao.
		//
		// (2026-10-13) A FORMA CONCEDIDA NAO COBRA O DEGRAU DE BAIXO, pelo mesmo argumento do passo 1: quem concedeu
		// ja respondeu por ela. O caso e o ORANGE, que mora na linha do Namekuseijin acima do Super Namekuseijin -- e o
		// dragao o da tambem a quem nunca comprou a forma de baixo. (O Mistico nunca chegou a esta pergunta: ele e o
		// primeiro da linha dele.)
		//
		// (2026-10-23) E A TECLA DA FORMA JA USADA QUE E DIVINA, OU QUE TEM 50% DE MAESTRIA NELA, PULA O DEGRAU -- o adendo do dono
		// ("um cara na base q tem 50% do ssj poderia ir da base direto pro ssj3"). So a tecla: o C continua subindo um por vez.
		FormaDef? ant = Catalogo.Anterior(d);
		if (ant != null && ant.Id != Catalogo.IdBase && (!d.SoPorConcessao || ConcedidaCobraODegrauDeTeste))
		{
			bool ok = d.PedeFormaAtual.Length > 0 ? Despertou(ant.Id) : EstaEmOuAcimaDe(ant);
			if (!ok && !vaiDireto) return RecusaForma.ForaDeOrdem;
		}

		// ============================ 5b. (2026-10-19) A CASCA DE BAIXO E DEGRAU DE QUEM A TEM ============================
		// O `next = fd_form + 1` do Frost Demon (`IcerTransform.dm:87`): o Mutante abre a casca UMA por vez, e cada uma e uma
		// forma com a cena dela. As supressoes sao `ForaDoTronco` pra que o NORMAL -- que nao tem nenhuma -- possa estar na
		// propria forma base sem ter passado pela 4a; so que assim nenhuma delas era o anterior de ninguem, e o passo 5 nao
		// cobrava nada: o `Proxima` escolhe o degrau MAIS FORTE que passa por aqui, e o Mutante pulava da 1a Forma (0,25x)
		// direto pra forma base (1x) num aperto so. A tecla de forma e a aba Formas pulavam junto.
		//
		// A REGRA E DE CASCA, E NAO DE RACA: o degrau imediatamente abaixo do alvo (`Catalogo.DegrauAbaixo`) e uma casca
		// (`EhCasca`) que ESTE corpo tem (a classe que ela pede e a dele)? Entao ela e cobrada como degrau. O
		// normal nao tem casca nenhuma e nao muda; descer continua livre (quem recua ja esta acima da casca cobrada).
		//
		// (2026-10-23) A casca e o degrau anterior de quem a tem, e por isso a tecla que pula o passo 5 pula esta tambem -- o Mutante
		// que ja assumiu a forma pedida e tem 50% na barra dela (a barra unica da raca) vai direto; o motor de instabilidade dele
		// continua valendo do outro lado (`FormasDeFrost.DegrauEstavel`).
		// ==================================================================================================================
		if (!PulaACascaDeTeste && Catalogo.DegrauAbaixo(d) is { } casca && EhCasca(casca)
			&& (casca.PedeClasseUmaDe.Length == 0 || Bate(casca.PedeClasseUmaDe, perfil.Classe))
			&& !EstaEmOuAcimaDe(casca) && !vaiDireto)
			return RecusaForma.ForaDeOrdem;

		// 6. MAESTRIA -- no degrau anterior, ou na forma que o campo apontar (ver PedeMaestriaDe).
		string deQuem = d.PedeMaestriaDe.Length > 0 ? d.PedeMaestriaDe : ant?.Id ?? Catalogo.IdBase;
		if (d.PedeMaestria > 0 && Maestria.De(deQuem) < d.PedeMaestria)
			return RecusaForma.SemMaestria;

		// 7. AS PORTAS DIVINAS.
		if (d.PedeGodKi >= 0 && perfil.GodKi < d.PedeGodKi) return RecusaForma.SemGodKi;
		if (d.PedeEnergiaUe > 0 && perfil.EnergiaUe < d.PedeEnergiaUe) return RecusaForma.SemEnergia;
		if (d.PedeProficienciaUi > 0 && perfil.ProficienciaUi < d.PedeProficienciaUi)
			return RecusaForma.SemMaestria;

		// 7b. (2026-10-30, o pedido 186) AS OUTRAS MAESTRIAS -- o SSJ1 dominado e o SSG a 50% do Blue. Depois do ki divino de proposito: ver
		//     FormaDef.PedeOutrasMaestrias.
		foreach ((string forma, double pct) in d.PedeOutrasMaestrias)
			if (Maestria.De(forma) < pct) return RecusaForma.SemMaestria;

		// 8. A PORTA E O BP BASE. Ver o cabecalho do Catalogo -- gatear pelo expresso deixaria a
		//    propria forma anterior "pagar" o requisito da seguinte.
		//
		//    E A PORTA E DESTE PERSONAGEM: no original cada um sorteia o proprio limiar ao nascer
		//    (`statsaiyan.dm:50-56`), e por isso um Saiyajin vira SSJ antes do irmao com o mesmo
		//    poder. Sem `Limiares` (save antigo, NPC) vale a constante -- o mesmo numero de antes.
		if (d.PortaBp > 0 && bpBase < PortaDeBp(d, fatorDaPorta)) return RecusaForma.SemPoder;

		// entrar numa forma no fio do Ki e cair dela no segundo seguinte
		if (kiFracao < 0.1) return RecusaForma.SemKi;

		// ============================ 9. A RAIVA -- POR ULTIMO, E SO PRO DESPERTAR ============================
		// Ver `Catalogo.RaivaExigida` pra derivacao (e pros dois degraus), e `supersaiyan.dm:163-170`
		// pro original: la o despertar checa o `Emotion` e, quando pega, escreve `hasbeast = 1` e
		// ENTREGA O VERB -- ou seja, a raiva paga a entrada UMA VEZ e depois a forma vira toggle.
		// `!Despertou(d.Id)` e essa frase: `Liberadas` e o `hasbeast` daqui.
		//
		// **COBRAR A RAIVA TODA VEZ SERIA OUTRA REGRA, E UMA REGRA PIOR**: o SSJ1 so voltaria com um
		// segundo amigo morto, e o que o dono descreveu como despertar viraria consumivel. E o
		// precedente ja estava escrito la em cima -- o `SoPorConcessao` do Mistico tambem so vale
		// enquanto ninguem concedeu (passo 0b).
		//
		// `>=` E NAO `==`, e e a metade da regra: quem esta em furia EXTREMA abre tudo o que a raiva comum
		// abre, porque quem viu um amigo morrer certamente viu um amigo cair. Com igualdade estrita o luto
		// FECHARIA as formas de raiva justamente pra quem mais tem direito a elas.
		//
		// ============================ POR QUE ELA E A ULTIMA DE TODAS ============================
		// Porque a ordem desta funcao E a mensagem (ver o cabecalho), e esta e a unica recusa da
		// lista que o jogador **nao pode ir resolver**. Todas as outras mandam fazer alguma coisa:
		// treinar BP, dominar o degrau anterior, amadurecer o ki divino, recuperar o folego. Se a
		// raiva viesse antes, um Saiyajin com um decimo do BP do SSJ1 ouviria "isso nao se alcanca
		// querendo" e pararia de treinar -- a mensagem certa pra ele e "ainda esta alem do seu
		// alcance", e ela so aparece se a porta de BP for perguntada primeiro.
		//
		// Deixando-a por ultimo, `SemFuria` passa a significar exatamente uma frase: **voce ja tem
		// TUDO o que se busca**. Que e o que o texto do `PorQueNao` diz, e a ordem e o que o torna
		// verdade em vez de promessa.
		// ====================================================================================================
		NivelDeRaiva pedeRaiva = Catalogo.RaivaExigida(d);
		if (pedeRaiva != NivelDeRaiva.Nenhuma && !Despertou(d.Id))
		{
			// O irritado fica ABAIXO da comum no enum, mas abre as formas que a comum abre (menos o Beast, que pede
			// a extrema). Sem esta linha o `>=` recusaria o SSJ1 pra quem so esta irritado.
			bool irritadoPagaAComum = perfil.Raiva == NivelDeRaiva.Irritado
				&& pedeRaiva == NivelDeRaiva.Comum
				&& !IrritadoNaoAbreFormaDeTeste;
			if (perfil.Raiva < pedeRaiva && !irritadoPagaAComum) return RecusaForma.SemFuria;

			// ============================ 9b. A RAIVA COMUM PAGA MAIS CARO -- o `if("Angry")` do DM ============================
			// O dono (2026-10-11): *"o rage normal tb faz vc se transformar da mesma forma q o extreme, porem o
			// requisito de bp pro rage normal liberar sua proxima transformacao e maior"*. No original e o
			// `switch(savant.Emotion)` de cada despertar: `"Very Angry"` entra pela porta, `"Angry"` cobra a
			// porta vezes um literal (`supersaiyan.dm:112`: `ssjat*1.2`; `:68`: `ssjat*1.5` no Legendary;
			// `heran.dm:29`: `ssjat*1.3`). O literal de cada forma e o `FormaDef.AgioNaRaivaComum`.
			//
			// A PORTA E A DO PERSONAGEM (o limiar sorteado), e o agio vai por cima dela -- nunca por cima do
			// corte de um mestre: `fatorDaPorta < 1` e a transformacao ASSISTIDA, que no DM chama a proc da
			// forma direto (`mst_form_apply`, `MasterStudent.dm:361`) e nao passa por este `switch`. La o
			// mestre acende justamente o "Angry" (`mst_ignite_anger`, `:405-409`) e o aluno entra pela metade.
			//
			// RECUSA PROPRIA, e nao `SemFuria` nem `SemPoder`: quem a ouve TEM a raiva que abre a forma e TEM
			// a porta dela. O que falta e a diferenca entre as duas raivas, e a frase precisa dizer isso
			// (`GameServer.FraseDaRecusa`) -- "falta poder" mandaria treinar quem esta a um luto de distancia,
			// e "falta furia" diria a quem esta enfurecido que ele nao esta.
			// ==========================================================================================================
			// O IRRITADO paga a porta x2,5 (uma constante so). A COMUM continua no agio dela -- antes este `if` cobria
			// tudo abaixo da extrema, porque so existia a comum. Os dois precos nao podem mais ser o mesmo `if`.
			if (perfil.Raiva == NivelDeRaiva.Irritado && fatorDaPorta >= 1 && !IrritadoSemPortaDeTeste
				&& d.PortaBp > 0 && bpBase < PortaDeBp(d) * Catalogo.PortaDoIrritado)
				return RecusaForma.SemPoderPraIrritado;
			if (perfil.Raiva == NivelDeRaiva.Comum && fatorDaPorta >= 1 && !RaivaComumSemAgioDeTeste
				&& d.PortaBp > 0 && bpBase < PortaDeBp(d) * d.AgioNaRaivaComum)
				return RecusaForma.SemPoderPraRaivaComum;
		}

		return RecusaForma.Pode;
	}

	/// <summary>
	/// "E SE ESTE CORPO ESTIVESSE EM <paramref name="emQual"/>?" -- o mesmo <see cref="Avaliar"/>, com a forma
	/// atual trocada so pela duracao da pergunta.
	///
	/// QUEM PRECISA DISTO e a subida pela raiva (<see cref="SubidaPelaRaiva"/>): pra saber se a furia de agora paga
	/// uma forma que so se alcanca de um degrau ACIMA de onde o corpo esta (o Super Saiyajin 2, pra quem esta na
	/// base com o Super Saiyajin ja despertado), e preciso perguntar ao funil A PARTIR DE LA. Refazer as contas
	/// do `Avaliar` com outro ponto de partida seria a segunda copia da regra; aqui a regra continua uma, e o que
	/// muda e so de onde ela e perguntada.
	///
	/// NAO MUDA NADA NO CORPO: `Atual` volta no `finally`, e a pergunta nao libera forma, nao gasta estreia e nao
	/// mexe em maestria (o `Avaliar` so le). O servidor resolve o jogo numa thread so, entao ninguem ve o estado
	/// do meio.
	/// </summary>
	public RecusaForma AvaliarEstandoEm(string emQual, string alvo, double bpBase, double kiFracao, bool caido,
										PerfilDeFormas perfil)
	{
		string deVerdade = Atual;
		Atual = emQual;
		try { return Avaliar(alvo, bpBase, kiFracao, caido, perfil); }
		finally { Atual = deVerdade; }
	}

	/// <summary>
	/// `valor` esta na lista, sem caixa? LACO CRU de proposito: o `Any` com lambda capturava `valor` e pagava o
	/// objeto da captura, o delegate e o enumerador do array (120 B por pergunta) -- e quem pergunta e o
	/// `Avaliar`, que o `Proxima` chama pra cada forma do catalogo.
	/// </summary>
	private static bool Bate(string[] lista, string valor)
	{
		foreach (string x in lista)
			if (string.Equals(x, valor, StringComparison.OrdinalIgnoreCase)) return true;
		return false;
	}

	/// <summary>
	/// O degrau exigido ja foi alcancado?
	///
	/// Os grades contam como SSJ1 pra quem vem depois -- eles SAO o SSJ1, so que inchado. Isso caiu
	/// naturalmente com a <see cref="FormaDef.Ordem"/>: o grade 2 e ordem 15, entao quem esta nele
	/// ja passou da ordem 10.
	/// </summary>
	private bool EstaEmOuAcimaDe(FormaDef exigido)
	{
		FormaDef? agora = Def;
		if (agora == null) return false;
		if (agora.Id == exigido.Id) return true;

		// ============================ ">=" E NAO ">" ============================
		// FORMAS IRMAS OCUPAM A MESMA ORDEM: o Rose e o Blue sao o mesmo degrau da escada divina,
		// um pra cada classe. Com ">" estrito, quem estava em Rose (ordem 20) nunca satisfazia
		// "acima do Blue (ordem 20)", e o Rose 2 ficava INALCANCAVEL -- sem mensagem de erro
		// nenhuma, so uma forma que nunca vinha. Quem achou foi a bancada, subindo a linha inteira.
		//
		// E nao abre buraco: o `exigido` vem sempre do `Catalogo.Anterior`, que so devolve entrada
		// de ordem ESTRITAMENTE menor. Estar na ordem dele significa estar num irmao dele, nunca
		// num degrau saltado.
		// =====================================================================
		return agora.Linha == exigido.Linha && agora.Ordem >= exigido.Ordem;
	}

	/// <summary>
	/// Entra na forma. Devolve se e a PRIMEIRA VEZ QUE A CENA ROLA -- e so isso.
	///
	/// Entrar tambem LIBERA (quem esteve numa forma sabe faze-la), mas as duas coisas saem por
	/// portas diferentes: o retorno e da ESTREIA. Quem entrar numa forma que ja foi liberada por
	/// fora -- o SSJ4 aberto pelo Oozaru Dourado dominado -- ganha a cena aqui, que e exatamente o
	/// que o dono pediu: "a cinematica q fizemos toca na primeira vez q ele se transformar em ssj4
	/// apertando o C".
	/// </summary>
	public bool Entrar(string id)
	{
		Atual = id;
		if (id == Catalogo.IdBase) return false;
		Liberar(id);
		return EstreiaVista.Add(Catalogo.Rede(id));
	}
}
