# Règles fiscales de facturation : état des validations

Document de travail, créé le 2026-12-06. Rien ici n'est implémenté.
Légende : **[VALIDÉ]** = confirmé par le comptable ou par vous ; **[AVIS IA]** = réponse d'une IA citant des sources secondaires, **non validée** ; **[À PRÉCISER]** = réponse reçue mais ambiguë ; **[OUVERT]** = pas de réponse.

## 1. Timbre fiscal
- **[VALIDÉ, comptable]** Un seul timbre par facture. Une facture mensuelle regroupant plusieurs BL porte donc un seul timbre.
- **[AVIS IA]** Montant : 1,000 DT par facture, sans seuil, ni lié au mode de paiement ni au type de client (art. 117-I-6° CDET). Exonération des factures d'exportation. S'ajoute après le TTC, hors base de TVA. À faire confirmer : montant actuel du paramètre `ParametresSociete`.
- **[DÉCISION, vous, 2026-12-06 ; non confirmée par le comptable]** Facture d'avoir : **par défaut, pas de timbre sur l'avoir** (pratique courante des outils de facturation). Prévoir un **paramètre société « timbre sur avoir : oui / non »** (défaut : non), pour changer si le comptable ou l'administration retient l'autre lecture.
- **[DÉCISION, vous, 2026-12-06]** **Ne jamais extourner le timbre de la facture d'origine** : le timbre est un droit distinct de la TVA ; l'avoir ne reverse que la TVA (et le HT), jamais le timbre. À reposer quand même au comptable pour confirmation.
- **[VALIDÉ, vous, 2026-12-06]** La société importe et ne fait **pas d'exportation** : l'exonération du timbre pour export n'est pas à implémenter (pas de cas à gérer).

## 2. FODEC
- **[AVIS IA]** Pas de FODEC facturé sur une revente en l'état de produits importés (payé à la douane, inclus dans le prix de revient). Si un FODEC est un jour facturé : taux 1 %, base HT après remise, et la TVA se calcule sur HT + FODEC (paramètre `BaseTvaInclutFodec` à passer à vrai dans ce cas).
- **Effet aujourd'hui** : aucun article n'est marqué FODEC, donc FODEC = 0, ce qui correspond à l'avis. Aucun changement de code requis.
- **[OUVERT]** La société transforme-t-elle ou conditionne-t-elle certains produits ?

## 3. Retenue à la source
- **[AVIS IA]** Opérée par le client (art. 52-I-g CIRPPIS) pour un paiement d'au moins 1 000 DT TTC. Taux 1,5 % (général), 1 % ou 0,5 % selon le régime d'IS du fournisseur. Base : TTC **sans** le timbre. Jamais déduite du total de la facture : elle apparaît au règlement (montant encaissé, montant retenu, référence du certificat). Facture soldée quand encaissement + retenue = total dû. Seuil appliqué au paiement, pas au BL.
- **[VALIDÉ, vous, 2026-12-06]** Aucun client public : la retenue de 25 % sur la TVA (État, collectivités, entreprises publiques) **n'est pas à implémenter**. À revoir si un client public apparaît un jour.
- **[AVIS IA]** Taux selon la situation du fournisseur : 1,5 % (cas général : IS au taux de droit commun, ou personne physique au régime réel) ; 1 % (IS à 20 %, selon une source) ; 0,5 % (IS à 10 % ou déduction des deux tiers). Les deux premières lignes se recoupent : le taux exact de la société reste à confirmer par le comptable.
- **[DÉCISION, vous, 2026-12-06]** Le **taux de la retenue est un paramètre**, pour que le logiciel convienne à tous les cas (1,5 %, 1 %, 0,5 %, et tout autre taux futur). Pas de taux en dur dans le code. **À décider avant S11** : niveau du paramètre (société seulement, ou modifiable par règlement pour coller au certificat remis par le client). Le montant réellement indiqué sur le certificat doit rester saisissable.
- **[DÉCISION, vous, 2026-12-06]** La société n'est pas encore créée : **valeur par défaut du paramètre = 1,5 % (cas général)**. Elle sera revue quand le régime d'imposition réel sera connu (la valeur reste modifiable, voir ci-dessus).
- **À faire en S11** (dette connue : le calcul actuel déduit la retenue deux fois et la fonde sur le HT).

## 4. Numérotation
- **[AVIS IA]** Série « ininterrompue » (art. 18-III-1 Code de la TVA), sans trou ni doublon. Aucun format imposé : `FAC-AAAA-NNNNN` acceptable. Avoirs dans la même série que les factures. Numéro attribué à la validation seulement ; jamais réutilisé, même pour une facture annulée (correction par avoir).
- **[VALIDÉ, vous]** La numérotation repart à 1 chaque exercice (année dans le numéro).
- **[VALIDÉ, vous]** Date de la facture = date de validation (pour que les numéros suivent l'ordre chronologique des dates). Exercice = année de cette date, pas celle du BL.
- **[OUVERT]** Exercice = année civile (à confirmer par les statuts).

## 5. Arrondi
- **[VALIDÉ, vous, 2026-12-06]** **Arrondi demi supérieur** (arrondi commercial au millime : 0,0005 devient 0,001, 0,0004 devient 0,000), lecture (a). C'est ce que fait l'application aujourd'hui (`AwayFromZero`). La lecture (b) (toujours le millime supérieur) est écartée.
- **[AVIS IA, 2026-12-06, non validé par le comptable]** Méthode recommandée : montants en dinars à 3 décimales, décimal exact ; prix unitaire non arrondi avant multiplication ; HT de ligne = quantité x prix - remise, arrondi au millime ; HT regroupé par taux de TVA, TVA calculée **une fois par taux** sur ce total, arrondie au millime ; total HT = somme des HT de ligne (sans nouvel arrondi) ; TTC = HT + TVA par taux, puis + timbre ; retenue sur le TTC hors timbre, arrondie au millime ; **arrondi commercial (demi supérieur)** partout, documenté ; montants stockés (jamais recalculés à l'affichage) ; l'avoir utilise exactement la même méthode, pour que facture et avoir se compensent au millime.
- **Écart probable avec l'application** [déduit, à revérifier dans le code avant de conclure] : `CalculTotaux` arrondit déjà au millime en `AwayFromZero` et calcule la TVA par taux, ce qui correspond à cette méthode ; si c'est bien le sens de « vers le haut » du comptable, il n'y aurait rien à changer. Le sens exact de « vers le haut » reste à faire confirmer (lecture (a) ou (b) ci-dessus).

## 6. Mentions légales (art. 18-II Code de la TVA)
- **[AVIS IA]** Obligatoires : date de l'opération, identification et adresse du client, matricule fiscal du vendeur et du client (s'il est soumis à la déclaration d'existence), désignation, prix HT, taux et montants de TVA ; pour plusieurs taux, un HT et une TVA par taux. Le montant en lettres, le registre de commerce et le capital ne figurent pas dans cet article (usages du droit commercial).
- À traiter en S12 (PDF).

## 7. Facture électronique
- **[VALIDÉ, comptable]** Au stade de la mise en place, mais à **anticiper**.
- Aucune règle technique reçue : on n'implémente rien, on garde la conception compatible (données de facture structurées, immuables après validation, numérotation transactionnelle, tous les montants et mentions disponibles en données et pas seulement dans le PDF). Les exigences techniques (format, signature, plateforme) sont à demander au comptable avant S12.

## 8. Avoirs
- **[AVIS IA]** Une facture validée se corrige par un avoir : il référence la facture d'origine (numéro et date), reverse la TVA, indique le motif, et suit la même série que les factures. À traiter en S13.

**Décisions de l'utilisateur du 2026-12-16 pour S13 (non validées par le comptable)** : avoir total ou partiel (lignes et quantités) ; remise globale et FODEC de la facture repris ; aucun timbre sur l'avoir, timbre de la facture jamais extourné (donc une facture entièrement créditée garde un reste dû égal au timbre) ; série de numéros propre « AV » (et non la série des factures, contrairement à l'avis IA ci-dessus) ; retour en stock au choix par ligne ; facture déjà réglée : avoir refusé tant que le remboursement ou le crédit client n'est pas décidé ; retenue à la source non touchée par un avoir (à voir avec le comptable : une retenue déjà prévue sur la facture d'origine). Questions pour le comptable : mentions obligatoires d'un avoir, délai pour émettre un avoir, TVA récupérée sur l'avoir selon la période, avoir sur facture avec retenue à la source.

## 9. Réponses reçues le 2026-12-16 (avis d'une IA, NON validées par le comptable) : retenue à la source, règlements, rappels
Texte collé par l'utilisateur, rédigé comme une réponse d'IA (« votre société de négoce en gros d'électronique ») : aucune source n'est vérifiable ici, donc **tout est [AVIS IA]**, rien n'est [VALIDÉ]. Les points qui **contredisent** une réponse précédente sont signalés : ils doivent aller au comptable.

### 9.1 Contradictions avec les réponses précédentes (à trancher par le comptable, avant tout codage qui en dépend)
- **Taux de retenue (A1)** : cette réponse dit 1 % pour une société à l'IS de droit commun (15, 20 ou 25 %), 0,5 % à 10 %, 1,5 % à 35/40 % ou sans justificatif, et propose **1 % par défaut**. La réponse du 2026-12-06 (section 3) disait 1,5 % « cas général ». Les deux IA ne s'accordent pas. **Décision en vigueur inchangée : taux = paramètre, défaut 1,5 %** (décision de l'utilisateur du 2026-12-06), jusqu'à la réponse du comptable.
- **Seuil de 1 000 DT (A3)** : cette réponse l'apprécie « par facture ET par règlement regroupé » et conclut que 1 200 DT payés en 700 + 500 donnent une retenue sur les 1 200 DT (au prorata de chaque paiement). La section 3 disait « seuil appliqué au paiement, pas au BL » (700 et 500 seraient alors sous le seuil). **Contradiction directe** : à trancher. Conséquence pour le logiciel : le montant proposé n'est qu'une suggestion, le montant réel du certificat reste toujours saisissable (décision du 2026-12-06).
- **Plafond espèces (6)** : 5 000 DT, mais « TTC » côté client et « HT » côté fournisseur dans la même réponse ; sanctions citées (20 % et 8 %) non vérifiées. Le logiciel pourrait seulement **alerter** (paramètre), jamais bloquer ; à confirmer.

### 9.2 Points cohérents avec ce qui est déjà décidé (restent [AVIS IA])
- Retenue : base = TTC hors timbre ; constatée **au règlement** avec la référence du certificat ; facture soldée quand encaissement net + retenue = TTC dû ; montant réellement retenu sur le certificat à enregistrer en cas d'écart de taux ; client sans matricule fiscal (particulier, passager) : pas de retenue ; clients à cocher « soumis » dans la fiche. Confirme le choix de ne jamais déduire la retenue du total de la facture.
- Timbre : 1,000 DT par facture ; aucun timbre sur l'avoir, jamais extourné.
- Exercice : année civile, sauf statuts. Arrondi : commercial classique au millime (lecture (a), déjà appliquée). FODEC : aucun pour une revente en l'état.
- Facture électronique : XML TEIF, signature électronique, plateforme TTN (El Fatoora) ; **non obligatoire en 2026 pour un grossiste de biens** hors cas particuliers (à valider) : confirme « anticiper sans implémenter ».

### 9.3 Nouveautés à ne PAS implémenter sans accord (affirmations non vérifiées ou hors périmètre du logiciel)
- **Certificat de retenue via la plateforme TEJ, obligatoire depuis le 2026-01-01** ; que faire sans certificat (« solde impayé » ou « perte non déductible »). Le logiciel ne fera que **stocker la référence du certificat** ; le traitement comptable relève du comptable.
- **Écritures comptables** citées (compte 4191 avances, compte d'écart de règlement, perte) : le logiciel n'est pas une comptabilité, rien à implémenter.
- **Chèques** : plafond de 30 000 DT par chèque, « loi 2024-41 », vérification de provision par un service « TuniChèque » : **non vérifié, à ne pas coder**.
- **Date d'un règlement par chèque ou traite** : date de réception (en portefeuille), la banque n'étant touchée qu'à la remise ; **chèque impayé** = annulation de l'encaissement et réouverture de la créance. Proposition raisonnable, à valider.
- **Acompte avant facture, trop-perçu** : avance ou crédit client, imputable sur la facture suivante ou remboursable, sans avoir si pas d'erreur de facturation. Cela demande un **compte client** (solde d'avance) qui n'existe pas encore : décision de périmètre avant S11.
- **Pénalités de retard, escompte** : non obligatoires sur la facture ; mention libre.
