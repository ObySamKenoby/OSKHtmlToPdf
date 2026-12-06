<?xml version="1.0" encoding="utf-8"?>
<!--
  Default style sheet of the table of contents of OSKHtmlToPdf (XSLT 1.0).

  Input: the XML of the outline of the document, root "outline" in the namespace http://wkhtmltopdf.org/outline, with nested
  "item" elements that have the attributes "title", "page", "link" (placeholder URL, to use as href of the link to the item)
  and "backLink" (HTML identifier of the entry in the table of contents). The items of the first level are the objects of the
  document and are not listed: the entries of the table of contents are their children.

  Output: an HTML page with the title as heading and nested lists without bullets; each entry is a row with its text, a dotted
  line and its page number aligned to the right, on the last line of a text that wraps; the whole row is the link. The page
  has a white background.

  Parameters, set by the converter from the options of the table of contents:
    title             title of the table of contents
    links             true to make each row a link to its heading
    dottedLines       true to draw the dotted line between text and page number
    textSizeShrink    factor of the text size at each level below the first
    levelIndentation  indentation of each level below the first, in points
-->
<xsl:stylesheet version="1.0"
    xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
    xmlns:outline="http://wkhtmltopdf.org/outline"
    exclude-result-prefixes="outline">

  <xsl:output method="html" encoding="utf-8" doctype-system="about:legacy-compat" indent="no"/>

  <xsl:param name="title" select="'Table of Contents'"/>
  <xsl:param name="links" select="true()"/>
  <xsl:param name="dottedLines" select="true()"/>
  <xsl:param name="textSizeShrink" select="0.8"/>
  <xsl:param name="levelIndentation" select="11.338582677165354"/>

  <xsl:template match="/outline:outline">
    <html>
      <head>
        <title><xsl:value-of select="$title"/></title>
        <style>
          body { margin: 0; color: #000; background: #fff; font-family: sans-serif; font-size: 12pt; }
          h1 { margin: 0 0 0.8em; font-size: 1.6em; text-align: center; }
          ul { margin: 0; padding: 0; list-style: none; }
          ul ul { margin-left: <xsl:value-of select="$levelIndentation"/>pt; font-size: <xsl:value-of select="$textSizeShrink"/>em; }
          .entry { display: block; position: relative; padding: 0.15em 3em 0.15em 0; line-height: 1.25; color: inherit;
                   text-decoration: none; break-inside: avoid; }
          .fill { position: absolute; left: 0; right: 0; bottom: 0.45em; }
          .dotted .fill { border-bottom: 1px dotted #000; }
          .text { position: relative; padding-right: 0.3em; background: #fff; }
          .page { position: absolute; right: 0; bottom: 0.15em; padding-left: 0.3em; background: #fff; }
        </style>
      </head>
      <body>
        <xsl:if test="$dottedLines">
          <xsl:attribute name="class">dotted</xsl:attribute>
        </xsl:if>
        <h1><xsl:value-of select="$title"/></h1>
        <xsl:if test="outline:item/outline:item">
          <ul>
            <xsl:apply-templates select="outline:item/outline:item"/>
          </ul>
        </xsl:if>
      </body>
    </html>
  </xsl:template>

  <xsl:template match="outline:item">
    <li>
      <xsl:choose>
        <xsl:when test="$links">
          <a class="entry" href="{@link}" id="{@backLink}">
            <xsl:call-template name="row"/>
          </a>
        </xsl:when>
        <xsl:otherwise>
          <div class="entry" id="{@backLink}">
            <xsl:call-template name="row"/>
          </div>
        </xsl:otherwise>
      </xsl:choose>
      <xsl:if test="outline:item">
        <ul>
          <xsl:apply-templates select="outline:item"/>
        </ul>
      </xsl:if>
    </li>
  </xsl:template>

  <!-- The dotted line runs under the whole last line of the row and the text and the page number hide it with their
       background, so it goes from the end of the text to the number also when the text wraps -->
  <xsl:template name="row">
    <span class="fill"></span>
    <span class="text"><xsl:value-of select="@title"/></span>
    <span class="page"><xsl:value-of select="@page"/></span>
  </xsl:template>

</xsl:stylesheet>
