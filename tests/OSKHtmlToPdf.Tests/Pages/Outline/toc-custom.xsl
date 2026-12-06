<?xml version="1.0" encoding="utf-8"?>
<!-- Custom style sheet of the tests: imports the templates of the entries, uses the parameters and a relative style sheet -->
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:o="http://wkhtmltopdf.org/outline"
    exclude-result-prefixes="o">
  <xsl:import href="imported/toc-entries.xsl"/>
  <xsl:output method="html" encoding="utf-8" doctype-system="about:legacy-compat"/>
  <xsl:param name="title"/>
  <xsl:param name="links"/>
  <xsl:param name="dottedLines"/>
  <xsl:param name="textSizeShrink"/>
  <xsl:param name="levelIndentation"/>
  <xsl:template match="/o:outline">
    <html>
      <head>
        <title>Custom page title</title>
        <link rel="stylesheet" href="toc-custom.css"/>
      </head>
      <body>
        <p class="parameters">Custom <xsl:value-of select="$title"/> links=<xsl:value-of select="$links"/>
          dotted=<xsl:value-of select="$dottedLines"/> shrink=<xsl:value-of select="$textSizeShrink"/>
          indentation=<xsl:value-of select="$levelIndentation"/></p>
        <p class="resource">Resource</p>
        <xsl:apply-templates select="o:item/o:item"/>
      </body>
    </html>
  </xsl:template>
</xsl:stylesheet>
